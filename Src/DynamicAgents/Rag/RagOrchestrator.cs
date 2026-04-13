using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.LLM;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;
using Wisc.Mind.Application.Interfaces;
using Wisc.Mind.Application.Services;
using Wisc.Mind.Services;
using Wisc.Mind.DynamicAgents.Core; // For GeminiIntentClassifier if needed

namespace Wisc.Mind.DynamicAgents.Rag
{
    /// <summary>
    /// RAG Orchestrator - Domain-agnostic query generation
    /// Task 1: Now fetches business rules dynamically from external provider
    /// </summary>
    public class RagOrchestrator : IRagOrchestrator
    {
        private readonly IIntentClassifier _intentClassifier;
        private readonly HierarchicalMetadataFetcher _metadataFetcher;
        private readonly IMetadataContextBuilder _contextBuilder;
        private readonly ICommandGenerator _commandGenerator;
        private readonly IValidationEngine _validationEngine;
        private readonly IBusinessRuleProvider _businessRuleProvider;
        private readonly ICommandExecutor _commandExecutor; // Phase 2-B: Transaction execution
        private readonly IDmlDryRunService _dryRunService; // Phase 3-3: Advanced Dry-Run
        private readonly ILogger<RagOrchestrator> _logger;

        // Phase 2-B: Action intent detection
        private static readonly HashSet<string> ActionIntents = new(StringComparer.OrdinalIgnoreCase)
        {
            "INSERT", "UPDATE", "DELETE", "CREATE", "MODIFY", "ADD", "REMOVE"
        };

        public RagOrchestrator(
            IIntentClassifier intentClassifier,
            HierarchicalMetadataFetcher metadataFetcher,
            IMetadataContextBuilder contextBuilder,
            ICommandGenerator commandGenerator,
            IValidationEngine validationEngine,
            IBusinessRuleProvider businessRuleProvider,
            ICommandExecutor commandExecutor, // Phase 2-B
            IDmlDryRunService dryRunService, // Phase 3-3
            ILogger<RagOrchestrator> logger)
        {
            _intentClassifier = intentClassifier;
            _metadataFetcher = metadataFetcher;
            _contextBuilder = contextBuilder;
            _commandGenerator = commandGenerator;
            _validationEngine = validationEngine;
            _businessRuleProvider = businessRuleProvider;
            _commandExecutor = commandExecutor;
            _dryRunService = dryRunService;
            _logger = logger;
        }

        public async Task<RagResult> ProcessAsync(RagRequest request)
        {
            var stopwatch = Stopwatch.StartNew();
            int retryCount = 0;
            string? originalSql = null;
            string? errorMessage = null;

            try
            {
                _logger.LogInformation("RAG Process started: {Speech}", request.Speech);

                // 1. Classify intent
                var intent = await _intentClassifier.ClassifyAsync(request.Speech);
                _logger.LogDebug("Intent: {Intent}", intent.PrimaryIntent);

                // 2. Fetch selective metadata with column-level filtering (Task 3.1)
                var schema = await _metadataFetcher.FetchForQueryAsync(request.DatabaseId, request.Speech, intent);

                // 3. Fetch business rules dynamically (Task 1: Domain decoupling)
                var formattedRules = await _businessRuleProvider.GetFormattedRulesAsync(
                    intent.PrimaryIntent, request.DatabaseId);
                _logger.LogDebug("Loaded business rules for intent '{Intent}': {RulesPreview}", 
                    intent.PrimaryIntent, formattedRules.Substring(0, Math.Min(100, formattedRules.Length)));

                // 4. Build context prompt with external rules
                var contextPrompt = _contextBuilder.BuildContext(intent, schema, request.DbType, formattedRules);

                // 5. Generate SQL (initial attempt)
                var commandResult = await _commandGenerator.GenerateAsync(contextPrompt, request.Speech, request.DbType);
                originalSql = commandResult.Sql;

                // 6. Validate (use DML validation for action intents)
                var isActionIntent = IsActionIntentDetected(intent.PrimaryIntent, commandResult.Sql);
                ValidationResult validation;

                if (isActionIntent)
                {
                    var dmlType = DetectDmlType(commandResult.Sql);
                    validation = await _validationEngine.ValidateActionAsync(
                        commandResult.Sql, schema, request.DbType, dmlType);
                }
                else
                {
                    validation = await _validationEngine.ValidateAsync(commandResult.Sql, schema, request.DbType);
                }

                // 7. Self-Correction: If validation failed, retry once with refinement
                if (!validation.IsValid && validation.Errors.Count > 0)
                {
                    errorMessage = string.Join("; ", validation.Errors.Select(e => e.Message));
                    _logger.LogWarning("Initial SQL validation failed. Attempting self-correction. Error: {Error}", errorMessage);

                    // Retry once (Max 1 retry as per requirement)
                    retryCount = 1;
                    commandResult = await _commandGenerator.RefineQueryAsync(
                        contextPrompt, request.Speech, request.DbType, commandResult.Sql, errorMessage);

                    // Re-validate the corrected SQL
                    if (isActionIntent)
                    {
                        var dmlType = DetectDmlType(commandResult.Sql);
                        validation = await _validationEngine.ValidateActionAsync(
                            commandResult.Sql, schema, request.DbType, dmlType);
                    }
                    else
                    {
                        validation = await _validationEngine.ValidateAsync(commandResult.Sql, schema, request.DbType);
                    }

                    _logger.LogInformation("Self-correction completed. Validation after retry: {IsValid}", validation.IsValid);
                }

                // Collect relevant tables
                var relevantTables = schema.Tables.Select(t => t.TableName).ToList();

                // Phase 2-B: Handle Action Intent with Dry-Run and Execution
                TransactionSummary? transactionSummary = null;
                Wisc.Mind.DynamicAgents.Rag.Interfaces.ExecutionPreview? preview = null;

                if (isActionIntent && validation.IsValid && !string.IsNullOrEmpty(request.ConnectionString))
                {
                    if (request.UserId == null)
                    {
                        _logger.LogError("Action intent detected but no UserId provided in request");
                        return new RagResult
                        {
                            Success = false,
                            ErrorMessage = "UserId is required for DML operations",
                            DetectedIntent = intent.PrimaryIntent,
                            IsActionIntent = true
                        };
                    }

                    // Step 1: Advanced Dry-Run Preview (always run first for safety)
                    _logger.LogInformation("🔍 [ActionIntent] Running advanced dry-run preview for user confirmation");
                    var dbType = request.DbType ?? "SQLServer";
                    var dryRunResult = await _dryRunService.PreviewAsync(commandResult.Sql, request.ConnectionString, dbType);

                    // Convert DryRunResult to ExecutionPreview for compatibility
                    preview = new Wisc.Mind.DynamicAgents.Rag.Interfaces.ExecutionPreview
                    {
                        CanPreview = dryRunResult.CanExecute,
                        EstimatedAffectedRows = dryRunResult.EstimatedAffectedRows,
                        Description = dryRunResult.Message ?? "No preview available",
                        TablesAffected = dryRunResult.TablesAffected,
                        RiskLevel = dryRunResult.RiskLevel.ToString()
                    };

                    // Phase 4-3: Confirmation Gate - Check for high-impact operations based on RiskLevel
                    var dmlType = DetectDmlType(commandResult.Sql);
                    var isHighImpact = dryRunResult.RiskLevel == DryRunRiskLevel.High ||
                                       dryRunResult.RiskLevel == DryRunRiskLevel.Critical;

                    if (isHighImpact)
                    {
                        _logger.LogWarning(
                            "⚠️ [Confirmation Gate] HIGH-IMPACT operation detected | Type: {DmlType} | Risk: {RiskLevel} | Affected: {Rows} | Requires explicit confirmation",
                            dmlType, dryRunResult.RiskLevel, dryRunResult.EstimatedAffectedRows);
                    }

                    // Check for critical safety issues that block execution
                    if (dryRunResult.RiskLevel == DryRunRiskLevel.Critical && !dryRunResult.CanExecute)
                    {
                        _logger.LogError(
                            "🚫 [Confirmation Gate] CRITICAL SAFETY ISSUES - Execution blocked | Issues: {Issues}",
                            string.Join("; ", dryRunResult.SafetyIssues));

                        return new RagResult
                        {
                            Success = false,
                            GeneratedSql = commandResult.Sql,
                            Explanation = $"⚠️ EXECUTION BLOCKED - Critical safety issues detected:\n{string.Join("\n", dryRunResult.SafetyIssues)}",
                            DetectedIntent = intent.PrimaryIntent,
                            Validation = validation,
                            RelevantTables = relevantTables,
                            IsActionIntent = true,
                            IsDryRun = false,
                            Preview = new Interfaces.ExecutionPreview
                            {
                                CanPreview = false,
                                EstimatedAffectedRows = 0,
                                Description = $"Blocked: {string.Join("; ", dryRunResult.SafetyIssues)}",
                                TablesAffected = dryRunResult.TablesAffected,
                                RiskLevel = "CRITICAL"
                            },
                            ProcessingTimeMs = stopwatch.ElapsedMilliseconds,
                            TokenCount = contextPrompt.Length
                        };
                    }

                    // Step 2: If user requested dry-run only, return preview
                    if (request.IsDryRun)
                    {
                        _logger.LogInformation("📋 [ActionIntent] Dry-run mode - returning preview only");

                        var explanation = $"[DRY RUN PREVIEW] {commandResult.Explanation}\n\n";
                        explanation += $"Estimated Impact: {preview?.Description}\n";

                        if (isHighImpact)
                        {
                            explanation += "\n⚠️ HIGH-IMPACT OPERATION: This action requires explicit user confirmation before execution.\n";
                            explanation += $"Operation: {dmlType} | Estimated affected rows: {preview?.EstimatedAffectedRows}\n";
                            if (dmlType == "DELETE")
                                explanation += "⚠️ WARNING: DELETE operations are destructive and cannot be undone!\n";
                        }

                        return new RagResult
                        {
                            Success = true,
                            GeneratedSql = commandResult.Sql,
                            Explanation = explanation,
                            DetectedIntent = intent.PrimaryIntent,
                            Validation = validation,
                            RelevantTables = relevantTables,
                            IsActionIntent = true,
                            IsDryRun = true,
                            Preview = new Interfaces.ExecutionPreview
                            {
                                CanPreview = preview?.CanPreview ?? false,
                                EstimatedAffectedRows = preview?.EstimatedAffectedRows ?? 0,
                                Description = preview?.Description ?? "No preview available",
                                TablesAffected = relevantTables,
                                RiskLevel = isHighImpact ? "HIGH" : "LOW"
                            },
                            ProcessingTimeMs = stopwatch.ElapsedMilliseconds,
                            TokenCount = contextPrompt.Length
                        };
                    }

                    // Phase 4-3: Confirmation Gate - Block execution if high-impact and not confirmed
                    if (isHighImpact && request.RequireConfirmation)
                    {
                        _logger.LogWarning(
                            "🚫 [Confirmation Gate] BLOCKING execution | High-impact operation requires confirmation | Type: {DmlType}",
                            dmlType);

                        return new RagResult
                        {
                            Success = false, // Not executed yet
                            GeneratedSql = commandResult.Sql,
                            Explanation = $"⚠️ CONFIRMATION REQUIRED\n\n" +
                                $"This {dmlType} operation is HIGH-IMPACT:\n" +
                                $"- Estimated affected rows: {preview?.EstimatedAffectedRows}\n" +
                                $"- Target table(s): {string.Join(", ", relevantTables)}\n\n" +
                                $"To execute, send the request again with RequireConfirmation=false or confirm in the UI.",
                            DetectedIntent = intent.PrimaryIntent,
                            Validation = validation,
                            RelevantTables = relevantTables,
                            IsActionIntent = true,
                            IsDryRun = false, // Not a dry run, just blocked
                            Preview = new Interfaces.ExecutionPreview
                            {
                                CanPreview = preview?.CanPreview ?? false,
                                EstimatedAffectedRows = preview?.EstimatedAffectedRows ?? 0,
                                Description = preview?.Description ?? "Preview unavailable",
                                TablesAffected = relevantTables,
                                RiskLevel = "HIGH"
                            },
                            ProcessingTimeMs = stopwatch.ElapsedMilliseconds,
                            TokenCount = contextPrompt.Length
                        };
                    }

                    // Step 3: Execute the action (if not dry-run and passed confirmation gate)
                    _logger.LogInformation("⚡ [ActionIntent] Executing DML operation (confirmation passed)");

                    var executionResult = await _commandExecutor.ExecuteSingleAsync(
                        commandResult.Sql,
                        request.ConnectionString,
                        request.UserId.Value,
                        intent.PrimaryIntent,
                            dryRun: false);

                        transactionSummary = new TransactionSummary
                        {
                            TransactionId = executionResult.TransactionId,
                            Executed = true,
                            Committed = executionResult.Committed,
                            RolledBack = executionResult.RolledBack,
                            TotalSteps = 1,
                            SuccessfulSteps = executionResult.Success ? 1 : 0,
                            FailedSteps = executionResult.Success ? 0 : 1,
                            TotalAffectedRows = executionResult.AffectedRows,
                            ExecutionTimeMs = stopwatch.ElapsedMilliseconds,
                            StatusMessage = executionResult.Success
                                ? $"✅ Executed successfully. Affected {executionResult.AffectedRows} row(s)."
                                : $"❌ Execution failed: {executionResult.ErrorMessage}"
                        };

                    // Update validation success based on execution result
                    if (!executionResult.Success)
                    {
                        validation.IsValid = false;
                        validation.Errors.Add(new ValidationError
                        {
                            Message = executionResult.ErrorMessage ?? "Execution failed",
                            Type = "ExecutionError",
                            Severity = "Error"
                        });
                    }
                }

                var ragResult = new RagResult
                {
                    Success = validation.IsValid,
                    GeneratedSql = commandResult.Sql,
                    Explanation = commandResult.Explanation,
                    DetectedIntent = intent.PrimaryIntent,
                    Validation = validation,
                    RelevantTables = relevantTables,
                    ProcessingTimeMs = stopwatch.ElapsedMilliseconds,
                    TokenCount = contextPrompt.Length, // Approximate
                    WasRetried = retryCount > 0,
                    OriginalSql = retryCount > 0 ? originalSql : null,
                    ErrorMessage = retryCount > 0 ? errorMessage : null,
                    RetryCount = retryCount,
                    // Phase 2-B: Action execution results
                    IsActionIntent = isActionIntent,
                    IsDryRun = request.IsDryRun,
                    TransactionSummary = transactionSummary,
                    Preview = preview != null ? new Interfaces.ExecutionPreview
                    {
                        CanPreview = preview.CanPreview,
                        EstimatedAffectedRows = preview.EstimatedAffectedRows,
                        Description = preview.Description ?? "No description available",
                        TablesAffected = relevantTables
                    } : null
                };

                _logger.LogInformation(
                    "RAG Process completed: Success={Success}, Time={Time}ms, Retried={Retried}, IsAction={IsAction}",
                    ragResult.Success, ragResult.ProcessingTimeMs, ragResult.WasRetried, ragResult.IsActionIntent);

                return ragResult;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "RAG Process failed");

                // If exception occurred and we have an original SQL, try to return result with retry info
                if (retryCount > 0)
                {
                    return new RagResult
                    {
                        Success = false,
                        Explanation = ex.Message,
                        WasRetried = true,
                        OriginalSql = originalSql,
                        ErrorMessage = errorMessage ?? ex.Message,
                        RetryCount = retryCount,
                        ProcessingTimeMs = stopwatch.ElapsedMilliseconds
                    };
                }

                return new RagResult
                {
                    Success = false,
                    Explanation = ex.Message,
                    ProcessingTimeMs = stopwatch.ElapsedMilliseconds
                };
            }
            finally
            {
                stopwatch.Stop();
            }
        }

        /// <summary>
        /// Process a request with correction based on user feedback or error message
        /// This is used by the Controller's GenerateCorrectedSql method
        /// </summary>
        public async Task<RagResult> ProcessWithCorrectionAsync(RagRequest request, string failedSql, string errorMessage)
        {
            var stopwatch = Stopwatch.StartNew();

            try
            {
                _logger.LogInformation("RAG Process with Correction started: {Speech}", request.Speech);

                // 1. Classify intent
                var intent = await _intentClassifier.ClassifyAsync(request.Speech);

                // 2. Fetch metadata
                var schema = await _metadataFetcher.FetchForQueryAsync(request.DatabaseId, request.Speech, intent);

                // 3. Fetch business rules dynamically (Task 1)
                var formattedRules = await _businessRuleProvider.GetFormattedRulesAsync(
                    intent.PrimaryIntent, request.DatabaseId);

                // 4. Build context with dynamic rules
                var contextPrompt = _contextBuilder.BuildContext(intent, schema, request.DbType, formattedRules);

                // 5. Generate corrected SQL directly using refinement
                var commandResult = await _commandGenerator.RefineQueryAsync(
                    contextPrompt, request.Speech, request.DbType, failedSql, errorMessage);

                // 6. Validate the corrected SQL
                var validation = await _validationEngine.ValidateAsync(commandResult.Sql, schema, request.DbType);

                var relevantTables = schema.Tables.Select(t => t.TableName).ToList();

                var ragResult = new RagResult
                {
                    Success = validation.IsValid,
                    GeneratedSql = commandResult.Sql,
                    Explanation = $"[USER-CORRECTED] {commandResult.Explanation}",
                    DetectedIntent = intent.PrimaryIntent,
                    Validation = validation,
                    RelevantTables = relevantTables,
                    ProcessingTimeMs = stopwatch.ElapsedMilliseconds,
                    TokenCount = contextPrompt.Length,
                    WasRetried = true,
                    OriginalSql = failedSql,
                    ErrorMessage = errorMessage,
                    RetryCount = 1
                };

                _logger.LogInformation("RAG Process with Correction completed: Success={Success}", ragResult.Success);

                return ragResult;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "RAG Process with Correction failed");
                return new RagResult
                {
                    Success = false,
                    Explanation = ex.Message,
                    WasRetried = true,
                    OriginalSql = failedSql,
                    ErrorMessage = errorMessage,
                    RetryCount = 1,
                    ProcessingTimeMs = stopwatch.ElapsedMilliseconds
                };
            }
            finally
            {
                stopwatch.Stop();
            }
        }

        #region Phase 2-B: Helper Methods

        /// <summary>
        /// Detect if the intent or SQL indicates an Action (DML) operation
        /// </summary>
        private bool IsActionIntentDetected(string intent, string sql)
        {
            // Check intent
            if (ActionIntents.Contains(intent))
                return true;

            // Check SQL for DML keywords
            var upperSql = sql.Trim().ToUpper();
            if (upperSql.StartsWith("INSERT") ||
                upperSql.StartsWith("UPDATE") ||
                upperSql.StartsWith("DELETE"))
                return true;

            return false;
        }

        /// <summary>
        /// Detect the specific DML type from SQL
        /// </summary>
        private string DetectDmlType(string sql)
        {
            var upper = sql.Trim().ToUpper();
            if (upper.StartsWith("INSERT")) return "INSERT";
            if (upper.StartsWith("UPDATE")) return "UPDATE";
            if (upper.StartsWith("DELETE")) return "DELETE";
            return "UNKNOWN";
        }

        /// <summary>
        /// Determine if operation is high-impact based on preview and DML type
        /// </summary>
        private bool IsHighImpactOperation(Wisc.Mind.Application.Services.ExecutionPreview? preview, string dmlType)
        {
            if (preview == null || !preview.CanPreview)
                return false;

            // DELETE is always considered high-impact
            if (dmlType == "DELETE" && preview.EstimatedAffectedRows > 0)
                return true;

            // UPDATE affecting many rows is high-impact
            if (dmlType == "UPDATE" && preview.EstimatedAffectedRows > 10)
                return true;

            // INSERT is generally not high-impact unless bulk insert
            if (dmlType == "INSERT" && preview.EstimatedAffectedRows > 100)
                return true;

            return false;
        }

        #endregion
    }
}
