using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace WISC.AI.Mind
{
    /// <summary>
    /// AI Orchestrator - High-level coordination
    /// Full pipeline: Schema → Prompt → SQL → Validation
    /// </summary>
    public class AiOrchestrator : IAiOrchestrator
    {
        private readonly ILogger<AiOrchestrator>? _logger;
        private readonly ISqlGenerator _sqlGenerator;
        private readonly ISchemaFormatter _schemaFormatter;
        private readonly ISqlValidator _sqlValidator;

        public AiOrchestrator(
            ILogger<AiOrchestrator>? logger = null,
            ISqlGenerator? sqlGenerator = null,
            ISchemaFormatter? schemaFormatter = null,
            ISqlValidator? sqlValidator = null)
        {
            _logger = logger;
            _sqlGenerator = sqlGenerator ?? new SqlGenerator();
            _schemaFormatter = schemaFormatter ?? new SchemaFormatter();
            _sqlValidator = sqlValidator ?? new SqlValidator();
        }

        /// <summary>
        /// Full pipeline: Schema → Prompt → SQL → Validation
        /// </summary>
        public async Task<AiOrchestrationResult> ProcessAsync(
            string rawSchemaJson,
            string userPrompt,
            OrchestrationOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            options ??= new OrchestrationOptions();
            var stopwatch = Stopwatch.StartNew();
            var result = new AiOrchestrationResult
            {
                OriginalPrompt = userPrompt,
                Steps = new List<OrchestrationStep>()
            };

            try
            {
                _logger?.LogInformation("Starting AI orchestration for prompt: {Prompt}", userPrompt);

                // Step 1: Validate Schema
                var schemaStep = new OrchestrationStep { StepName = "SchemaValidation" };
                var schemaValidation = _schemaFormatter.ValidateSchema(rawSchemaJson);
                schemaStep.Success = schemaValidation.IsValid;
                schemaStep.Output = $"Tables: {schemaValidation.TableCount}, Columns: {schemaValidation.ColumnCount}";
                if (!schemaValidation.IsValid)
                    schemaStep.Error = string.Join(", ", schemaValidation.Errors);
                result.Steps.Add(schemaStep);

                if (!schemaValidation.IsValid)
                {
                    result.Success = false;
                    result.ErrorMessage = $"Invalid schema: {schemaStep.Error}";
                    result.UsedFallback = true;
                    result.FallbackMessage = KhaledAiDefaults.GetFallbackMessage("ar");
                    return result;
                }

                // Step 2: Generate SQL
                var genStep = new OrchestrationStep { StepName = "SqlGeneration" };
                var genStopwatch = Stopwatch.StartNew();

                var genOptions = new GenerationOptions
                {
                    DatabaseType = _schemaFormatter.DetectDatabaseType(rawSchemaJson),
                    Language = "ar", // Default to Arabic per Khaled's spec
                    ValidateOutput = !options.SkipValidation,
                    MaxTokens = KhaledAiDefaults.DefaultMaxTokens,
                    Temperature = KhaledAiDefaults.DefaultTemperature
                };

                var genResult = await _sqlGenerator.GenerateSqlAsync(
                    rawSchemaJson, userPrompt, genOptions, cancellationToken);

                genStopwatch.Stop();
                genStep.DurationMs = genStopwatch.ElapsedMilliseconds;
                genStep.Success = genResult.Success;
                genStep.Output = genResult.Success ? "Generated successfully" : genResult.ErrorMessage;
                result.Steps.Add(genStep);

                result.DetectedLanguage = genResult.DetectedLanguage;

                if (!genResult.Success)
                {
                    result.Success = false;
                    result.ErrorMessage = genResult.ErrorMessage;
                    result.UsedFallback = genResult.WasAmbiguous;
                    result.FallbackMessage = genResult.FallbackMessage;
                    return result;
                }

                result.FinalSql = genResult.GeneratedSql;

                // Step 3: Security Check (unless skipped)
                if (!options.SkipSecurityCheck)
                {
                    var secStep = new OrchestrationStep { StepName = "SecurityCheck" };
                    var securityCheck = _sqlValidator.CheckSecurity(result.FinalSql);
                    secStep.Success = securityCheck.IsSafe;
                    secStep.Output = $"Risk Level: {securityCheck.RiskLevel}";
                    if (!securityCheck.IsSafe)
                        secStep.Error = string.Join(", ", securityCheck.DetectedRisks);
                    result.Steps.Add(secStep);
                }

                // Step 4: Danger Check
                var dangerStep = new OrchestrationStep { StepName = "DangerCheck" };
                var dangerCheck = _sqlValidator.CheckForDangers(result.FinalSql);
                dangerStep.Success = dangerCheck.Level < RiskLevel.High;
                dangerStep.Output = $"Danger Level: {dangerCheck.Level}, Requires Confirmation: {dangerCheck.RequiresConfirmation}";
                if (dangerCheck.HasDangerousOperations)
                    dangerStep.Error = string.Join(", ", dangerCheck.DetectedRisks);
                result.Steps.Add(dangerStep);

                // Step 5: Validation (unless skipped)
                if (!options.SkipValidation)
                {
                    var valStep = new OrchestrationStep { StepName = "SqlValidation" };
                    var validation = _sqlValidator.ValidateAgainstSchema(result.FinalSql, rawSchemaJson);
                    valStep.Success = validation.IsValid;
                    valStep.Output = $"Tables: {validation.ReferencedTables?.Count ?? 0}";
                    if (!validation.IsValid)
                        valStep.Error = string.Join(", ", validation.Errors);
                    result.Steps.Add(valStep);

                    if (!validation.IsValid)
                    {
                        result.Warnings = validation.Warnings;
                    }
                }

                result.Success = true;

                _logger?.LogInformation(
                    "AI orchestration completed successfully | SQL: {Sql} | Time: {Time}ms",
                    result.FinalSql.Substring(0, Math.Min(50, result.FinalSql.Length)),
                    stopwatch.ElapsedMilliseconds);
            }
            catch (OperationCanceledException)
            {
                result.Success = false;
                result.ErrorMessage = "Orchestration was cancelled";
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error in AI orchestration");
                result.Success = false;
                result.ErrorMessage = ex.Message;
                result.UsedFallback = true;
                result.FallbackMessage = KhaledAiDefaults.GetFallbackMessage("ar");
            }
            finally
            {
                stopwatch.Stop();
                result.TotalTimeMs = stopwatch.ElapsedMilliseconds;
            }

            return result;
        }

        /// <summary>
        /// Quick generation without full validation
        /// </summary>
        public async Task<string> QuickGenerateAsync(
            string rawSchemaJson,
            string userPrompt,
            CancellationToken cancellationToken = default)
        {
            var result = await _sqlGenerator.GenerateSqlAsync(
                rawSchemaJson, userPrompt, cancellationToken);

            return result.Success ? result.GeneratedSql : "";
        }
    }
}
