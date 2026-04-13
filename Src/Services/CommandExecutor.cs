using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Application.Services;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.DynamicAgents.Rag;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;
using Wisc.Mind.DynamicAgents.Rag.Models;
using Wisc.Mind.Infrastructure.Data;
using Wisc.Mind.Models;
using Wisc.Mind.Services;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// Phase 2: Command Executor Service
    /// Executes DML operations with transaction safety
    /// The execution layer for AI-driven ERP write operations
    /// </summary>
    public interface ICommandExecutor
    {
        /// <summary>
        /// Execute a single DML statement within a transaction
        /// </summary>
        Task<ExecutionResult> ExecuteSingleAsync(
            string sql,
            string connectionString,
            Guid userId,
            string operationType,
            Dictionary<string, object>? parameters = null,
            bool dryRun = false,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Execute multiple DML statements atomically
        /// </summary>
        Task<MultiStepExecutionResult> ExecuteMultiAsync(
            List<string> sqlStatements,
            string connectionString,
            Guid userId,
            string operationName,
            bool dryRun = false,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Execute a complex multi-step operation
        /// </summary>
        Task<MultiStepExecutionResult> ExecuteMultiStepAsync(
            MultiStepOperation operation,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Preview the impact of an operation without executing (dry-run)
        /// </summary>
        Task<ExecutionPreview> PreviewAsync(
            string sql,
            string connectionString,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Validate a DML statement before execution
        /// </summary>
        Task<Wisc.Mind.DynamicAgents.Rag.Interfaces.ValidationResult> ValidateAsync(
            string sql,
            HierarchicalSchema schema,
            string dbType);
    }

    /// <summary>
    /// Command Executor Implementation
    /// CRIT-1: Implements Row-Level Security (RLS)
    /// CRIT-2: Implements Outbox Pattern for Transaction-Audit Atomicity
    /// </summary>
    public class CommandExecutor : ICommandExecutor
    {
        private readonly ITransactionOrchestrator _transactionOrchestrator;
        private readonly IValidationEngine _validationEngine;
        private readonly IAuditService _auditService;
        private readonly IUserContext _userContext;
        private readonly IDatabaseRoleService _roleService;
        private readonly AiPermissionMatrix _permissionMatrix;
        private readonly WiscMindDbContext _dbContext;
        private readonly IRlsService _rlsService;
        private readonly ILogger<CommandExecutor> _logger;

        public CommandExecutor(
            ITransactionOrchestrator transactionOrchestrator,
            IValidationEngine validationEngine,
            IAuditService auditService,
            IUserContext userContext,
            IDatabaseRoleService roleService,
            AiPermissionMatrix permissionMatrix,
            WiscMindDbContext dbContext,
            IRlsService rlsService,
            ILogger<CommandExecutor> logger)
        {
            _transactionOrchestrator = transactionOrchestrator;
            _validationEngine = validationEngine;
            _auditService = auditService;
            _userContext = userContext;
            _roleService = roleService;
            _permissionMatrix = permissionMatrix;
            _dbContext = dbContext;
            _rlsService = rlsService;
            _logger = logger;
        }

        /// <summary>
        /// Execute a single DML statement with full safety checks
        /// </summary>
        public async Task<ExecutionResult> ExecuteSingleAsync(
            string sql,
            string connectionString,
            Guid userId,
            string operationType,
            Dictionary<string, object>? parameters = null,
            bool dryRun = false,
            CancellationToken cancellationToken = default)
        {
            var executionId = Guid.NewGuid();
            var startTime = DateTime.UtcNow;

            _logger.LogInformation(
                "⚡ [Execution {ExecutionId}] SINGLE {OperationType} | DryRun: {DryRun}",
                executionId, operationType, dryRun);

            try
            {
                // Step 1: Safety Validation
                var dmlType = DetectDmlType(sql);
                if (dmlType == "UNKNOWN")
                {
                    return new ExecutionResult
                    {
                        Success = false,
                        ExecutionId = executionId,
                        ErrorMessage = "Only INSERT, UPDATE, DELETE operations are supported"
                    };
                }

                // Validate with DML safety rules
                var validation = await _validationEngine.ValidateActionAsync(
                    sql, null!, DetectDatabaseType(connectionString), dmlType);

                if (!validation.IsValid)
                {
                    var errorMsg = string.Join("; ", validation.Errors.Select(e => e.Message));
                    _logger.LogWarning(
                        "🚫 [Execution {ExecutionId}] VALIDATION FAILED | {Error}",
                        executionId, errorMsg);

                    return new ExecutionResult
                    {
                        Success = false,
                        ExecutionId = executionId,
                        ErrorMessage = errorMsg,
                        SuggestedFix = validation.SuggestedFix
                    };
                }

                // Step 1b: Permission Gate - Check AI Permission Matrix
                var tableName = ExtractTableNameFromSql(sql, dmlType);
                var dbType = DetectDatabaseType(connectionString);

                // Extract database ID from connection string hash for permission context
                var databaseId = ExtractDatabaseIdFromConnectionString(connectionString);
                var permissionCheck = _permissionMatrix.CheckPermission(databaseId, userId, dmlType, tableName);

                if (!permissionCheck.Allowed)
                {
                    _logger.LogError(
                        "🚫 [Execution {ExecutionId}] PERMISSION DENIED | User: {UserId} | Table: {Table} | Operation: {Op} | Reason: {Reason}",
                        executionId, userId, tableName, dmlType, permissionCheck.Reason);

                    return new ExecutionResult
                    {
                        Success = false,
                        ExecutionId = executionId,
                        ErrorMessage = $"Permission denied: {permissionCheck.Reason}"
                    };
                }

                _logger.LogInformation(
                    "✅ [Execution {ExecutionId}] Permission granted | User: {UserId} | Table: {Table} | Operation: {Op}",
                    executionId, userId, tableName, dmlType);

                // Step 1c: Security Gate - Validate Connection Role (NOT db_owner)
                var roleValidation = await _roleService.ValidateConnectionRoleAsync(connectionString, dbType, cancellationToken);
                if (!roleValidation.IsValid)
                {
                    _logger.LogError(
                        "🚫 [Execution {ExecutionId}] SECURITY VIOLATION | AI using privileged account | User: {User} | Roles: {Roles}",
                        executionId, roleValidation.Username, string.Join(", ", roleValidation.Roles));

                    return new ExecutionResult
                    {
                        Success = false,
                        ExecutionId = executionId,
                        ErrorMessage = $"SECURITY ALERT: {roleValidation.ErrorMessage}. AI must use restricted role."
                    };
                }

                _logger.LogInformation(
                    "✅ [Execution {ExecutionId}] Role validated | User: {User} | Type: {RoleType}",
                    executionId, roleValidation.Username, roleValidation.RoleType);

                // Step 2: Dry Run Mode (Preview only)
                if (dryRun)
                {
                    var preview = await PreviewAsync(sql, connectionString, cancellationToken);
                    return new ExecutionResult
                    {
                        Success = true,
                        ExecutionId = executionId,
                        IsDryRun = true,
                        AffectedRows = preview.EstimatedAffectedRows,
                        Message = $"DRY RUN: {preview.Description}"
                    };
                }

                // Step 2b: CRIT-1 - Apply Row-Level Security
                string securedSql;
                var rlsWarnings = new List<string>();
                try
                {
                    var rlsResult = await _rlsService.ApplyRlsAsync(sql, databaseId);
                    securedSql = rlsResult.ModifiedSql;
                    
                    if (rlsResult.RlsApplied)
                    {
                        _logger.LogWarning(
                            "🔒 [Execution {ExecutionId}] RLS APPLIED | Tables: {Tables} | Tenant: {TenantId}",
                            executionId, string.Join(", ", rlsResult.ProtectedTables), rlsResult.TenantId);
                    }
                    
                    if (rlsResult.Warnings?.Any() == true)
                    {
                        rlsWarnings.AddRange(rlsResult.Warnings);
                    }
                }
                catch (RlsSecurityException ex)
                {
                    _logger.LogError(
                        "🚫 [Execution {ExecutionId}] RLS SECURITY VIOLATION | {Error}",
                        executionId, ex.Message);
                    
                    return new ExecutionResult
                    {
                        Success = false,
                        ExecutionId = executionId,
                        ErrorMessage = $"RLS Security Error: {ex.Message}"
                    };
                }

                // Step 3: Execute within transaction
                var multiStep = new MultiStepOperation(operationType, $"Single {dmlType} operation", userId)
                {
                    ConnectionString = connectionString,
                    DatabaseType = DetectDatabaseType(connectionString),
                    IsDryRun = false,
                    RequiresConfirmation = false
                };

                // Use secured SQL (with RLS filters) for execution
                multiStep.AddStep(securedSql, $"{dmlType} operation (RLS)", parameters);

                var result = await _transactionOrchestrator.ExecuteMultiStepAsync(
                    multiStep, connectionString, userId, cancellationToken);

                // CRIT-2: Outbox Pattern - Write to outbox in local transaction
                // Store the SECURED SQL in audit trail for proof of protection
                Guid? outboxId = null;
                if (result.Success && result.Committed)
                {
                    outboxId = await WriteToOutboxAsync(
                        transactionId: result.TransactionId,
                        databaseId: databaseId,
                        userRequest: operationType,
                        generatedSql: securedSql, // Store secured SQL, not raw
                        detectedIntent: dmlType,
                        operationType: dmlType,
                        tableName: tableName,
                        affectedRows: result.TotalAffectedRows,
                        success: result.Success,
                        errorMessage: result.FailureReason,
                        processingTimeMs: (long)(DateTime.UtcNow - startTime).TotalMilliseconds,
                        cancellationToken: cancellationToken);

                    if (!outboxId.HasValue)
                    {
                        // CRITICAL: Outbox write failed - this is a Ghost Transaction risk
                        // Log the error but don't fail the operation since data is already committed
                        _logger.LogError(
                            "🚨 [Execution {ExecutionId}] GHOST TRANSACTION RISK | Business data committed but outbox write failed | Transaction: {TransactionId}",
                            executionId, result.TransactionId);
                    }
                }

                // Combine warnings: RLS + Audit
                var warningMessage = CombineWarnings(rlsWarnings, outboxId == null ? "Audit logging delayed" : null);

                return new ExecutionResult
                {
                    Success = result.Success,
                    ExecutionId = executionId,
                    TransactionId = result.TransactionId,
                    AffectedRows = result.TotalAffectedRows,
                    Committed = result.Committed,
                    RolledBack = result.RolledBack,
                    ErrorMessage = result.FailureReason,
                    AuditLogId = outboxId, // Will be processed by OutboxProcessor
                    WarningMessage = warningMessage
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "❌ [Execution {ExecutionId}] FAILED | Error: {Error}",
                    executionId, ex.Message);

                return new ExecutionResult
                {
                    Success = false,
                    ExecutionId = executionId,
                    ErrorMessage = ex.Message
                };
            }
        }

        /// <summary>
        /// Execute multiple DML statements atomically
        /// </summary>
        public async Task<MultiStepExecutionResult> ExecuteMultiAsync(
            List<string> sqlStatements,
            string connectionString,
            Guid userId,
            string operationName,
            bool dryRun = false,
            CancellationToken cancellationToken = default)
        {
            var startTime = DateTime.UtcNow;
            _logger.LogInformation(
                "⚡ [Multi-Execution] {OperationName} | Steps: {Count} | DryRun: {DryRun}",
                operationName, sqlStatements.Count, dryRun);

            var databaseId = ExtractDatabaseIdFromConnectionString(connectionString);
            
            // Build multi-step operation
            var operation = new MultiStepOperation(operationName, $"Multi-step: {operationName}", userId)
            {
                ConnectionString = connectionString,
                DatabaseType = DetectDatabaseType(connectionString),
                IsDryRun = dryRun,
                RequiresConfirmation = sqlStatements.Count > 1
            };

            var allTables = new List<string>();
            var rlsWarnings = new List<string>();
            var securedStatements = new List<string>();
            
            for (int i = 0; i < sqlStatements.Count; i++)
            {
                var sql = sqlStatements[i];
                var dmlType = DetectDmlType(sql);

                // Validate each step
                var validation = await _validationEngine.ValidateActionAsync(
                    sql, null!, operation.DatabaseType, dmlType);

                if (!validation.IsValid)
                {
                    var errorMsg = string.Join("; ", validation.Errors.Select(e => e.Message));
                    _logger.LogWarning(
                        "🚫 [Multi-Execution] Step {Step} validation failed: {Error}",
                        i + 1, errorMsg);

                    return new MultiStepExecutionResult
                    {
                        Success = false,
                        FailureReason = $"Step {i + 1} validation failed: {errorMsg}"
                    };
                }

                // CRIT-1: Apply RLS to each statement
                string securedSql;
                try
                {
                    var rlsResult = await _rlsService.ApplyRlsAsync(sql, databaseId);
                    securedSql = rlsResult.ModifiedSql;
                    
                    if (rlsResult.RlsApplied)
                    {
                        _logger.LogDebug(
                            "🔒 [Multi-Execution] Step {Step} RLS applied | Tables: {Tables}",
                            i + 1, string.Join(", ", rlsResult.ProtectedTables));
                    }
                    
                    if (rlsResult.Warnings?.Any() == true)
                    {
                        rlsWarnings.AddRange(rlsResult.Warnings.Select(w => $"Step {i + 1}: {w}"));
                    }
                }
                catch (RlsSecurityException ex)
                {
                    _logger.LogError(
                        "🚫 [Multi-Execution] Step {Step} RLS SECURITY VIOLATION | {Error}",
                        i + 1, ex.Message);
                    
                    return new MultiStepExecutionResult
                    {
                        Success = false,
                        FailureReason = $"Step {i + 1} RLS Security Error: {ex.Message}"
                    };
                }

                // Extract table names for outbox (use original SQL for table extraction)
                var tableName = ExtractTableNameFromSql(sql, dmlType);
                if (tableName != "unknown" && !allTables.Contains(tableName))
                    allTables.Add(tableName);

                // Store secured SQL
                securedStatements.Add(securedSql);
                operation.AddStep(securedSql, $"Step {i + 1}: {dmlType} (RLS)");
            }

            // Calculate impact for logging
            var impact = operation.GetEstimatedImpact();
            _logger.LogInformation(
                "📊 [Multi-Execution] Impact: {RiskLevel} | Tables: {Tables}",
                impact.RiskDescription, string.Join(", ", impact.TablesAffected));

            // Execute atomically
            var result = await _transactionOrchestrator.ExecuteMultiStepAsync(
                operation, connectionString, userId, cancellationToken);

            // CRIT-2: Outbox Pattern - Write to outbox in local transaction
            // Store the SECURED SQL statements
            if (result.Success && result.Committed)
            {
                var outboxId = await WriteToOutboxAsync(
                    transactionId: result.TransactionId,
                    databaseId: databaseId,
                    userRequest: operationName,
                    generatedSql: string.Join("; ", securedStatements), // Secured SQL, not raw
                    detectedIntent: "MultiStep",
                    operationType: "MULTI",
                    tableName: string.Join(",", allTables),
                    affectedRows: result.TotalAffectedRows,
                    success: result.Success,
                    errorMessage: result.FailureReason,
                    processingTimeMs: (long)(DateTime.UtcNow - startTime).TotalMilliseconds,
                    cancellationToken: cancellationToken);

                result.AuditLogId = outboxId;
                
                // Combine warnings
                var warningMessage = CombineWarnings(rlsWarnings, outboxId == null ? "Audit logging delayed" : null);
                result.WarningMessage = warningMessage;
                
                if (!outboxId.HasValue)
                {
                    _logger.LogError(
                        "🚨 [Multi-Execution] GHOST TRANSACTION RISK | Business data committed but outbox write failed | Transaction: {TransactionId}",
                        result.TransactionId);
                }
            }

            return result;
        }

        /// <summary>
        /// Execute a pre-built multi-step operation
        /// </summary>
        public async Task<MultiStepExecutionResult> ExecuteMultiStepAsync(
            MultiStepOperation operation,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(operation.ConnectionString))
            {
                throw new ArgumentException("MultiStepOperation must have ConnectionString set");
            }

            var startTime = DateTime.UtcNow;
            _logger.LogInformation(
                "⚡ [MultiStep-Execution] {OperationName} | Steps: {Count} | User: {UserId}",
                operation.Name, operation.Steps.Count, operation.UserId);

            // CRIT-1: Apply RLS to each step before execution
            var databaseId = ExtractDatabaseIdFromConnectionString(operation.ConnectionString);
            var rlsWarnings = new List<string>();
            var securedOperation = new MultiStepOperation(operation.Name, operation.Description, operation.UserId)
            {
                ConnectionString = operation.ConnectionString,
                DatabaseType = operation.DatabaseType,
                IsDryRun = operation.IsDryRun,
                RequiresConfirmation = operation.RequiresConfirmation,
                SessionId = operation.SessionId
            };
            
            foreach (var step in operation.Steps)
            {
                try
                {
                    var rlsResult = await _rlsService.ApplyRlsAsync(step.Sql, databaseId);
                    var securedSql = rlsResult.ModifiedSql;
                    
                    if (rlsResult.RlsApplied)
                    {
                        _logger.LogDebug(
                            "🔒 [MultiStep-Execution] Step {Step} RLS applied | Tables: {Tables}",
                            step.StepNumber, string.Join(", ", rlsResult.ProtectedTables));
                    }
                    
                    if (rlsResult.Warnings?.Any() == true)
                    {
                        rlsWarnings.AddRange(rlsResult.Warnings.Select(w => $"Step {step.StepNumber}: {w}"));
                    }
                    
                    // Add step with secured SQL
                    securedOperation.AddStep(securedSql, step.Description + " (RLS)", step.Parameters);
                }
                catch (RlsSecurityException ex)
                {
                    _logger.LogError(
                        "🚫 [MultiStep-Execution] Step {Step} RLS SECURITY VIOLATION | {Error}",
                        step.StepNumber, ex.Message);
                    
                    return new MultiStepExecutionResult
                    {
                        Success = false,
                        FailureReason = $"Step {step.StepNumber} RLS Security Error: {ex.Message}"
                    };
                }
            }

            // Execute atomically with secured operation
            var result = await _transactionOrchestrator.ExecuteMultiStepAsync(
                securedOperation, operation.ConnectionString, operation.UserId, cancellationToken);

            // CRIT-2: Outbox Pattern - Write to outbox in local transaction
            if (result.Success && result.Committed)
            {
                // Collect all tables and secured SQL from the operation steps
                var allTables = securedOperation.Steps
                    .Select(s => ExtractTableNameFromSql(s.Sql, DetectDmlType(s.Sql)))
                    .Where(t => t != "unknown")
                    .Distinct()
                    .ToList();

                var allSql = string.Join("; ", securedOperation.Steps.Select(s => s.Sql));

                var outboxId = await WriteToOutboxAsync(
                    transactionId: result.TransactionId,
                    databaseId: databaseId,
                    userRequest: operation.Name,
                    generatedSql: allSql, // Secured SQL
                    detectedIntent: "MultiStepOperation",
                    operationType: "MULTI",
                    tableName: string.Join(",", allTables),
                    affectedRows: result.TotalAffectedRows,
                    success: result.Success,
                    errorMessage: result.FailureReason,
                    processingTimeMs: (long)(DateTime.UtcNow - startTime).TotalMilliseconds,
                    cancellationToken: cancellationToken);

                result.AuditLogId = outboxId;
                
                // Combine warnings
                var warningMessage = CombineWarnings(rlsWarnings, outboxId == null ? "Audit logging delayed" : null);
                result.WarningMessage = warningMessage;
                
                if (!outboxId.HasValue)
                {
                    _logger.LogError(
                        "🚨 [MultiStep-Execution] GHOST TRANSACTION RISK | Business data committed but outbox write failed | Transaction: {TransactionId}",
                        result.TransactionId);
                }
            }

            return result;
        }

        /// <summary>
        /// Preview operation impact without executing
        /// </summary>
        public async Task<ExecutionPreview> PreviewAsync(
            string sql,
            string connectionString,
            CancellationToken cancellationToken = default)
        {
            var dbType = DetectDatabaseType(connectionString);

            // Convert to SELECT COUNT to preview affected rows
            var previewSql = ConvertToCountQuery(sql);

            if (string.IsNullOrEmpty(previewSql))
            {
                return new ExecutionPreview
                {
                    CanPreview = false,
                    Description = "Preview not available for this query type"
                };
            }

            try
            {
                using var connection = CreateConnection(connectionString, dbType);
                await connection.OpenAsync(cancellationToken);

                using var command = connection.CreateCommand();
                command.CommandText = previewSql;
                command.CommandTimeout = 10;

                var count = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));

                await connection.CloseAsync();

                return new ExecutionPreview
                {
                    CanPreview = true,
                    EstimatedAffectedRows = count,
                    Description = $"Would affect approximately {count} row(s)",
                    OriginalSql = sql,
                    PreviewSql = previewSql
                };
            }
            catch (Exception ex)
            {
                return new ExecutionPreview
                {
                    CanPreview = false,
                    Description = $"Preview failed: {ex.Message}"
                };
            }
        }

        /// <summary>
        /// Validate DML statement
        /// </summary>
        public Task<Wisc.Mind.DynamicAgents.Rag.Interfaces.ValidationResult> ValidateAsync(
            string sql,
            HierarchicalSchema schema,
            string dbType)
        {
            var dmlType = DetectDmlType(sql);
            return _validationEngine.ValidateActionAsync(sql, schema, dbType, dmlType);
        }

        #region Private Helpers

        /// <summary>
        /// Extract table name from SQL statement for permission checking
        /// </summary>
        private string ExtractTableNameFromSql(string sql, string dmlType)
        {
            var upperSql = sql.ToUpper();

            switch (dmlType)
            {
                case "INSERT":
                    // INSERT INTO TableName ...
                    var insertMatch = Regex.Match(sql, @"INSERT\s+INTO\s+(\w+)", RegexOptions.IgnoreCase);
                    return insertMatch.Success ? insertMatch.Groups[1].Value : "unknown";

                case "UPDATE":
                    // UPDATE TableName SET ...
                    var updateMatch = Regex.Match(sql, @"UPDATE\s+(\w+)", RegexOptions.IgnoreCase);
                    return updateMatch.Success ? updateMatch.Groups[1].Value : "unknown";

                case "DELETE":
                    // DELETE FROM TableName ... OR DELETE TableName ...
                    var deleteMatch = Regex.Match(sql, @"DELETE\s+FROM\s+(\w+)", RegexOptions.IgnoreCase);
                    if (!deleteMatch.Success)
                        deleteMatch = Regex.Match(sql, @"DELETE\s+(\w+)", RegexOptions.IgnoreCase);
                    return deleteMatch.Success ? deleteMatch.Groups[1].Value : "unknown";

                default:
                    return "unknown";
            }
        }

        private string DetectDmlType(string sql)
        {
            var upper = sql.Trim().ToUpper();
            if (upper.StartsWith("INSERT")) return "INSERT";
            if (upper.StartsWith("UPDATE")) return "UPDATE";
            if (upper.StartsWith("DELETE")) return "DELETE";
            return "UNKNOWN";
        }

        private string DetectDatabaseType(string connectionString)
        {
            var cs = connectionString.ToLower();
            if (cs.Contains("host=") || cs.Contains("port=")) return "PostgreSQL";
            if (cs.Contains("oracle")) return "Oracle";
            return "SQLServer";
        }

        private Guid ExtractDatabaseIdFromConnectionString(string connectionString)
        {
            // Generate deterministic GUID from connection string hash
            // This ensures same DB always gets same ID without storing mapping
            using var sha256 = System.Security.Cryptography.SHA256.Create();
            var hash = sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(connectionString));
            return new Guid(hash.Take(16).ToArray());
        }

        private System.Data.Common.DbConnection CreateConnection(string connectionString, string dbType)
        {
            return dbType switch
            {
                "PostgreSQL" => new Npgsql.NpgsqlConnection(connectionString),
                "Oracle" => new Oracle.ManagedDataAccess.Client.OracleConnection(connectionString),
                _ => new Microsoft.Data.SqlClient.SqlConnection(connectionString)
            };
        }

        private string? ConvertToCountQuery(string sql)
        {
            var upper = sql.ToUpper();

            // For UPDATE/DELETE: Convert to SELECT COUNT with same WHERE
            if (upper.StartsWith("UPDATE") || upper.StartsWith("DELETE"))
            {
                var whereMatch = System.Text.RegularExpressions.Regex.Match(
                    sql, @"\bWHERE\b(.+)$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                if (whereMatch.Success)
                {
                    var tableMatch = System.Text.RegularExpressions.Regex.Match(
                        sql, @"(UPDATE|DELETE\s+FROM)\s+(\w+)",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                    if (tableMatch.Success)
                    {
                        var table = tableMatch.Groups[2].Value;
                        var whereClause = whereMatch.Groups[1].Value.Trim();
                        return $"SELECT COUNT(*) FROM {table} WHERE {whereClause}";
                    }
                }
            }

            // For INSERT: Count can't be previewed meaningfully
            if (upper.StartsWith("INSERT"))
            {
                return null;
            }

            return null;
        }

        /// <summary>
        /// Combine multiple warnings into single message
        /// </summary>
        private string? CombineWarnings(List<string> rlsWarnings, string? auditWarning)
        {
            var allWarnings = new List<string>();
            
            if (rlsWarnings?.Any() == true)
                allWarnings.AddRange(rlsWarnings);
            
            if (!string.IsNullOrEmpty(auditWarning))
                allWarnings.Add(auditWarning);
            
            return allWarnings.Any() ? string.Join("; ", allWarnings) : null;
        }

        /// <summary>
        /// CRIT-2: Write audit event to Outbox table
        /// This ensures the audit trail is persisted locally even if external audit service fails
        /// </summary>
        private async Task<Guid?> WriteToOutboxAsync(
            Guid transactionId,
            Guid databaseId,
            string userRequest,
            string? generatedSql,
            string? detectedIntent,
            string? operationType,
            string? tableName,
            int affectedRows,
            bool success,
            string? errorMessage,
            long processingTimeMs,
            CancellationToken cancellationToken)
        {
            try
            {
                // Create outbox entry
                var outboxEntry = new TransactionOutbox
                {
                    TransactionId = transactionId,
                    DatabaseId = databaseId,
                    UserId = _userContext.CurrentUserId,
                    UserName = _userContext.CurrentUserName,
                    ClientIp = _userContext.ClientIp,
                    UserRequest = userRequest.Length > 1000 ? userRequest.Substring(0, 1000) : userRequest,
                    GeneratedSql = generatedSql?.Length > 4000 ? generatedSql.Substring(0, 4000) : generatedSql,
                    DetectedIntent = detectedIntent,
                    OperationType = operationType,
                    TableName = tableName,
                    AffectedRows = affectedRows,
                    Success = success,
                    ErrorMessage = errorMessage?.Length > 2000 ? errorMessage.Substring(0, 2000) : errorMessage,
                    ProcessingTimeMs = processingTimeMs,
                    Status = OutboxStatus.Pending,
                    CreatedAt = DateTime.UtcNow
                };

                // Save to outbox in local transaction
                await _dbContext.TransactionOutboxes.AddAsync(outboxEntry, cancellationToken);
                await _dbContext.SaveChangesAsync(cancellationToken);

                _logger.LogDebug(
                    "📦 Outbox entry created | Id: {OutboxId} | Transaction: {TransactionId} | Status: {Status}",
                    outboxEntry.Id, transactionId, outboxEntry.Status);

                return outboxEntry.Id;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "❌ Failed to write to outbox | Transaction: {TransactionId} | Error: {Error}",
                    transactionId, ex.Message);
                return null;
            }
        }

        #endregion
    }

    #region Result Models

    /// <summary>
    /// Single execution result
    /// </summary>
    public class ExecutionResult
    {
        public bool Success { get; set; }
        public Guid ExecutionId { get; set; }
        public Guid? TransactionId { get; set; }
        public int AffectedRows { get; set; }
        public bool IsDryRun { get; set; }
        public bool Committed { get; set; }
        public bool RolledBack { get; set; }
        public string? ErrorMessage { get; set; }
        public string? SuggestedFix { get; set; }
        public string? Message { get; set; }
        public Guid? AuditLogId { get; set; }
        /// <summary>
        /// Warning message for non-critical failures (e.g., audit logging delayed)
        /// </summary>
        public string? WarningMessage { get; set; }
    }

    /// <summary>
    /// Execution preview for dry-run mode
    /// </summary>
    public class ExecutionPreview
    {
        public bool CanPreview { get; set; }
        public int EstimatedAffectedRows { get; set; }
        public string Description { get; set; } = string.Empty;
        public string? OriginalSql { get; set; }
        public string? PreviewSql { get; set; }
    }

    #endregion
}
