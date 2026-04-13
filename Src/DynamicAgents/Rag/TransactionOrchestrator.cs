using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Npgsql;
using Oracle.ManagedDataAccess.Client;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;
using Wisc.Mind.DynamicAgents.Rag.Models;

namespace Wisc.Mind.DynamicAgents.Rag
{
    /// <summary>
    /// Phase 2: Transaction Orchestrator Implementation
    /// Ensures atomic execution of multi-step DML operations
    /// The "Safety Heart" of WISC AI ERP
    /// </summary>
    public class TransactionOrchestrator : ITransactionOrchestrator
    {
        private readonly ILogger<TransactionOrchestrator> _logger;

        // Active transactions store (thread-safe)
        private readonly ConcurrentDictionary<Guid, TransactionContext> _activeTransactions = new();

        // Transaction lock for each transaction (prevents concurrent operations on same transaction)
        private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _transactionLocks = new();

        public TransactionOrchestrator(ILogger<TransactionOrchestrator> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Begin a new transaction scope
        /// </summary>
        public async Task<TransactionContext> BeginTransactionAsync(
            string connectionString,
            string operationType,
            Guid userId,
            Guid? sessionId = null,
            CancellationToken cancellationToken = default)
        {
            var transactionId = Guid.NewGuid();
            _logger.LogInformation(
                "🔄 [Transaction {TransactionId}] BEGIN | Type: {OperationType} | User: {UserId}",
                transactionId, operationType, userId);

            try
            {
                // Detect database type from connection string
                var dbType = DetectDatabaseType(connectionString);

                // Create connection based on database type
                DbConnection connection = dbType switch
                {
                    "PostgreSQL" => new NpgsqlConnection(connectionString),
                    "Oracle" => new OracleConnection(connectionString),
                    _ => new SqlConnection(connectionString)
                };

                await connection.OpenAsync(cancellationToken);

                // Begin transaction with appropriate isolation level
                var dbTransaction = await connection.BeginTransactionAsync(
                    IsolationLevel.Serializable, cancellationToken);

                var context = new TransactionContext
                {
                    TransactionId = transactionId,
                    UserId = userId,
                    SessionId = sessionId,
                    OperationType = operationType,
                    StartedAt = DateTime.UtcNow,
                    State = TransactionState.Active,
                    Connection = connection,
                    DbTransaction = dbTransaction,
                    ConnectionString = connectionString,
                    DatabaseType = dbType
                };

                // Store in active transactions
                _activeTransactions[transactionId] = context;
                _transactionLocks[transactionId] = new SemaphoreSlim(1, 1);

                _logger.LogInformation(
                    "✅ [Transaction {TransactionId}] STARTED | DB: {DatabaseType} | Isolation: Serializable",
                    transactionId, dbType);

                return context;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "❌ [Transaction {TransactionId}] FAILED to begin | Error: {Error}",
                    transactionId, ex.Message);
                throw new TransactionException($"Failed to begin transaction: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Add a DML operation to the transaction
        /// </summary>
        public async Task<OperationResult> AddOperationAsync(
            Guid transactionId,
            string sql,
            Dictionary<string, object>? parameters = null,
            string? description = null,
            CancellationToken cancellationToken = default)
        {
            if (!_activeTransactions.TryGetValue(transactionId, out var context))
            {
                throw new TransactionException($"Transaction {transactionId} not found or already completed");
            }

            // Acquire lock for this transaction
            var transactionLock = _transactionLocks[transactionId];
            await transactionLock.WaitAsync(cancellationToken);

            try
            {
                if (context.State != TransactionState.Active)
                {
                    throw new TransactionException($"Transaction {transactionId} is not active (State: {context.State})");
                }

                var stepNumber = context.Operations.Count + 1;
                var stepId = Guid.NewGuid();

                _logger.LogInformation(
                    "▶️ [Transaction {TransactionId}] Step {StepNumber}: {Description}",
                    transactionId, stepNumber, description ?? $"SQL Operation #{stepNumber}");

                var step = new OperationStep
                {
                    StepId = stepId,
                    StepNumber = stepNumber,
                    Sql = sql,
                    Parameters = parameters,
                    Description = description,
                    State = OperationState.Executing,
                    ExecutedAt = DateTime.UtcNow
                };

                context.Operations.Add(step);

                try
                {
                    // Execute the SQL
                    int affectedRows = 0;

                    if (context.DbTransaction?.Connection != null)
                    {
                        using var command = context.DbTransaction.Connection.CreateCommand();
                        command.Transaction = context.DbTransaction;
                        command.CommandText = sql;
                        command.CommandTimeout = 30;

                        // Add parameters
                        if (parameters != null)
                        {
                            foreach (var param in parameters)
                            {
                                var dbParam = command.CreateParameter();
                                dbParam.ParameterName = param.Key.StartsWith("@") ? param.Key : $"@{param.Key}";
                                dbParam.Value = param.Value ?? DBNull.Value;
                                command.Parameters.Add(dbParam);
                            }
                        }

                        affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);
                    }

                    step.AffectedRows = affectedRows;
                    step.State = OperationState.Success;

                    _logger.LogInformation(
                        "✅ [Transaction {TransactionId}] Step {StepNumber} COMPLETED | Affected: {AffectedRows}",
                        transactionId, stepNumber, affectedRows);

                    return new OperationResult
                    {
                        Success = true,
                        StepId = stepId,
                        AffectedRows = affectedRows
                    };
                }
                catch (Exception ex)
                {
                    step.State = OperationState.Failed;
                    step.ErrorMessage = ex.Message;

                    _logger.LogError(ex,
                        "❌ [Transaction {TransactionId}] Step {StepNumber} FAILED | Error: {Error}",
                        transactionId, stepNumber, ex.Message);

                    // Don't rollback here - let the caller decide based on OperationResult
                    return new OperationResult
                    {
                        Success = false,
                        StepId = stepId,
                        ErrorMessage = ex.Message
                    };
                }
            }
            finally
            {
                transactionLock.Release();
            }
        }

        /// <summary>
        /// Commit the transaction
        /// </summary>
        public async Task<CommitResult> CommitAsync(
            Guid transactionId,
            CancellationToken cancellationToken = default)
        {
            if (!_activeTransactions.TryGetValue(transactionId, out var context))
            {
                throw new TransactionException($"Transaction {transactionId} not found");
            }

            _logger.LogInformation(
                "💾 [Transaction {TransactionId}] COMMITTING | Operations: {Count}",
                transactionId, context.Operations.Count);

            try
            {
                context.State = TransactionState.Committing;

                // Commit the database transaction
                if (context.DbTransaction != null)
                {
                    await context.DbTransaction.CommitAsync(cancellationToken);
                }

                context.State = TransactionState.Committed;

                // Build result
                var result = new CommitResult
                {
                    Success = true,
                    TransactionId = transactionId,
                    CommittedAt = DateTime.UtcNow,
                    TotalOperations = context.Operations.Count,
                    TotalAffectedRows = context.Operations.Sum(o => o.AffectedRows),
                    Operations = context.Operations.Select(o => new OperationSummary
                    {
                        StepId = o.StepId,
                        StepNumber = o.StepNumber,
                        Description = o.Description,
                        AffectedRows = o.AffectedRows,
                        ExecutionTime = DateTime.UtcNow - o.ExecutedAt
                    }).ToList()
                };

                _logger.LogInformation(
                    "✅ [Transaction {TransactionId}] COMMITTED | Total Affected: {TotalRows}",
                    transactionId, result.TotalAffectedRows);

                // Cleanup
                await CleanupTransactionAsync(transactionId);

                return result;
            }
            catch (Exception ex)
            {
                context.State = TransactionState.Failed;
                _logger.LogError(ex,
                    "❌ [Transaction {TransactionId}] COMMIT FAILED | Error: {Error}",
                    transactionId, ex.Message);

                // Attempt rollback
                await RollbackAsync(transactionId, $"Commit failed: {ex.Message}", cancellationToken);

                throw new TransactionException($"Failed to commit transaction: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Rollback the transaction
        /// </summary>
        public async Task<RollbackResult> RollbackAsync(
            Guid transactionId,
            string reason,
            CancellationToken cancellationToken = default)
        {
            if (!_activeTransactions.TryGetValue(transactionId, out var context))
            {
                throw new TransactionException($"Transaction {transactionId} not found");
            }

            _logger.LogWarning(
                "🔄 [Transaction {TransactionId}] ROLLBACK INITIATED | Reason: {Reason}",
                transactionId, reason);

            var result = new RollbackResult
            {
                TransactionId = transactionId,
                Reason = reason,
                RolledBackAt = DateTime.UtcNow,
                Compensations = new List<CompensationResult>()
            };

            try
            {
                context.State = TransactionState.RollingBack;

                // Execute compensating operations if any are defined
                var successfulOps = context.Operations
                    .Where(o => o.State == OperationState.Success)
                    .OrderByDescending(o => o.StepNumber)
                    .ToList();

                if (successfulOps.Any())
                {
                    context.State = TransactionState.Compensating;
                    result.CompensationExecuted = true;

                    foreach (var op in successfulOps)
                    {
                        if (!string.IsNullOrEmpty(op.CompensationSql))
                        {
                            try
                            {
                                _logger.LogInformation(
                                    "🔄 [Transaction {TransactionId}] Compensating Step {StepNumber}",
                                    transactionId, op.StepNumber);

                                // Note: Compensation happens outside the main transaction
                                // since we're rolling back anyway
                                using var compConnection = CreateConnection(context.ConnectionString!, context.DatabaseType!);
                                await compConnection.OpenAsync(cancellationToken);

                                using var command = compConnection.CreateCommand();
                                command.CommandText = op.CompensationSql;
                                await command.ExecuteNonQueryAsync(cancellationToken);

                                await compConnection.CloseAsync();

                                result.Compensations.Add(new CompensationResult
                                {
                                    StepId = op.StepId,
                                    Success = true,
                                    CompensationSql = op.CompensationSql
                                });

                                op.State = OperationState.Compensated;
                            }
                            catch (Exception compEx)
                            {
                                _logger.LogError(compEx,
                                    "⚠️ [Transaction {TransactionId}] Compensation FAILED for Step {StepNumber}",
                                    transactionId, op.StepNumber);

                                result.Compensations.Add(new CompensationResult
                                {
                                    StepId = op.StepId,
                                    Success = false,
                                    CompensationSql = op.CompensationSql,
                                    ErrorMessage = compEx.Message
                                });
                            }
                        }
                    }
                }

                // Rollback the database transaction
                if (context.DbTransaction != null)
                {
                    await context.DbTransaction.RollbackAsync(cancellationToken);
                }

                context.State = TransactionState.RolledBack;
                result.Success = true;

                _logger.LogWarning(
                    "✅ [Transaction {TransactionId}] ROLLBACK COMPLETED | Compensations: {Count}",
                    transactionId, result.Compensations.Count);

                // Cleanup
                await CleanupTransactionAsync(transactionId);

                return result;
            }
            catch (Exception ex)
            {
                context.State = TransactionState.Failed;
                result.Success = false;
                result.ErrorMessage = ex.Message;

                _logger.LogError(ex,
                    "❌ [Transaction {TransactionId}] ROLLBACK FAILED | Error: {Error}",
                    transactionId, ex.Message);

                throw new TransactionException($"Failed to rollback transaction: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Execute a multi-step operation atomically
        /// </summary>
        public async Task<MultiStepExecutionResult> ExecuteMultiStepAsync(
            MultiStepOperation multiStepOperation,
            string connectionString,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            var result = new MultiStepExecutionResult
            {
                StepsTotal = multiStepOperation.Steps.Count,
                ExecutedSteps = new List<OperationStep>()
            };

            // Validate the operation
            var validation = multiStepOperation.Validate();
            if (!validation.IsValid)
            {
                result.Success = false;
                result.FailureReason = string.Join("; ", validation.Errors);
                return result;
            }

            // Begin transaction
            var transaction = await BeginTransactionAsync(
                connectionString,
                multiStepOperation.Steps.Count > 1 ? "MultiStep" : "SingleStep",
                userId,
                multiStepOperation.SessionId,
                cancellationToken);

            result.TransactionId = transaction.TransactionId;

            try
            {
                // Execute steps in order respecting dependencies
                var executedSteps = new HashSet<int>();
                var remainingSteps = multiStepOperation.Steps.ToList();

                while (remainingSteps.Any())
                {
                    // Find steps that can execute now (dependencies satisfied)
                    var executableSteps = remainingSteps.Where(s =>
                        s.DependsOn == null ||
                        !s.DependsOn.Any() ||
                        s.DependsOn.All(d => executedSteps.Contains(d))
                    ).ToList();

                    if (!executableSteps.Any())
                    {
                        throw new TransactionException("Circular dependency detected in operation steps");
                    }

                    foreach (var step in executableSteps.OrderBy(s => s.StepNumber))
                    {
                        var operationResult = await AddOperationAsync(
                            transaction.TransactionId,
                            step.Sql,
                            step.Parameters,
                            step.Description,
                            cancellationToken);

                        if (!operationResult.Success && !step.IsOptional)
                        {
                            // Fail the transaction
                            var rollbackResult = await RollbackAsync(
                                transaction.TransactionId,
                                $"Step {step.StepNumber} failed: {operationResult.ErrorMessage}",
                                cancellationToken);

                            result.Success = false;
                            result.Committed = false;
                            result.RolledBack = true;
                            result.FailureReason = operationResult.ErrorMessage;
                            result.StepsFailed++;
                            result.RollbackDetails = rollbackResult;

                            return result;
                        }

                        if (operationResult.Success)
                        {
                            result.StepsSuccessful++;
                            executedSteps.Add(step.StepNumber);
                        }
                        else
                        {
                            // Optional step failed - continue
                            result.StepsFailed++;
                            _logger.LogWarning(
                                "⚠️ [Transaction {TransactionId}] Optional Step {StepNumber} failed, continuing",
                                transaction.TransactionId, step.StepNumber);
                        }

                        result.TotalAffectedRows += operationResult.AffectedRows;
                    }

                    remainingSteps = remainingSteps.Except(executableSteps).ToList();
                }

                // All steps successful - commit
                var commitResult = await CommitAsync(transaction.TransactionId, cancellationToken);

                result.Success = true;
                result.Committed = true;
                result.RolledBack = false;

                return result;
            }
            catch (Exception ex)
            {
                // Ensure rollback on any exception
                try
                {
                    var rollbackResult = await RollbackAsync(
                        transaction.TransactionId,
                        $"Exception: {ex.Message}",
                        cancellationToken);

                    result.RollbackDetails = rollbackResult;
                }
                catch { /* Best effort rollback */ }

                result.Success = false;
                result.Committed = false;
                result.RolledBack = true;
                result.FailureReason = ex.Message;

                return result;
            }
        }

        /// <summary>
        /// Get transaction status
        /// </summary>
        public Task<TransactionStatus> GetTransactionStatusAsync(Guid transactionId)
        {
            if (!_activeTransactions.TryGetValue(transactionId, out var context))
            {
                return Task.FromResult(new TransactionStatus
                {
                    TransactionId = transactionId,
                    State = TransactionState.Failed,
                    Operations = new List<OperationStep>()
                });
            }

            var status = new TransactionStatus
            {
                TransactionId = transactionId,
                State = context.State,
                StartedAt = context.StartedAt,
                CompletedOperations = context.Operations.Count(o => o.State == OperationState.Success),
                FailedOperations = context.Operations.Count(o => o.State == OperationState.Failed),
                Operations = context.Operations.ToList(),
                CurrentOperation = context.Operations.LastOrDefault(o => o.State == OperationState.Executing)?.Description
            };

            return Task.FromResult(status);
        }

        /// <summary>
        /// Create a savepoint
        /// </summary>
        public async Task CreateSavepointAsync(
            Guid transactionId,
            string savepointName,
            CancellationToken cancellationToken = default)
        {
            if (!_activeTransactions.TryGetValue(transactionId, out var context))
            {
                throw new TransactionException($"Transaction {transactionId} not found");
            }

            if (context.DbTransaction?.Connection == null)
            {
                throw new TransactionException("Transaction connection is not available");
            }

            // Savepoints are supported in Npgsql (PostgreSQL)
            if (context.DatabaseType == "PostgreSQL" && context.DbTransaction is NpgsqlTransaction npgsqlTran)
            {
                await npgsqlTran.SaveAsync(savepointName, cancellationToken);
                _logger.LogInformation(
                    "📍 [Transaction {TransactionId}] Savepoint '{SavepointName}' created",
                    transactionId, savepointName);
            }
            else
            {
                _logger.LogWarning(
                    "⚠️ [Transaction {TransactionId}] Savepoints not supported for {DatabaseType}",
                    transactionId, context.DatabaseType);
            }
        }

        /// <summary>
        /// Rollback to savepoint
        /// </summary>
        public async Task RollbackToSavepointAsync(
            Guid transactionId,
            string savepointName,
            CancellationToken cancellationToken = default)
        {
            if (!_activeTransactions.TryGetValue(transactionId, out var context))
            {
                throw new TransactionException($"Transaction {transactionId} not found");
            }

            if (context.DbTransaction?.Connection == null)
            {
                throw new TransactionException("Transaction connection is not available");
            }

            // Rollback to savepoint supported in Npgsql (PostgreSQL)
            if (context.DatabaseType == "PostgreSQL" && context.DbTransaction is NpgsqlTransaction npgsqlTran)
            {
                await npgsqlTran.RollbackAsync(savepointName, cancellationToken);
                _logger.LogInformation(
                    "🔄 [Transaction {TransactionId}] Rolled back to savepoint '{SavepointName}'",
                    transactionId, savepointName);
            }
            else
            {
                _logger.LogWarning(
                    "⚠️ [Transaction {TransactionId}] Savepoint rollback not supported for {DatabaseType}",
                    transactionId, context.DatabaseType);
            }
        }

        #region Private Helpers

        private string DetectDatabaseType(string connectionString)
        {
            var cs = connectionString.ToLower();
            if (cs.Contains("host=") || cs.Contains("port=") || cs.Contains("postgresql"))
                return "PostgreSQL";
            if (cs.Contains("data source=") || cs.Contains("@") && cs.Contains("oracle"))
                return "Oracle";
            return "SQLServer";
        }

        private DbConnection CreateConnection(string connectionString, string dbType)
        {
            return dbType switch
            {
                "PostgreSQL" => new NpgsqlConnection(connectionString),
                "Oracle" => new OracleConnection(connectionString),
                _ => new SqlConnection(connectionString)
            };
        }

        private async Task CleanupTransactionAsync(Guid transactionId)
        {
            if (_activeTransactions.TryRemove(transactionId, out var context))
            {
                // Close connection
                if (context.Connection?.State == ConnectionState.Open)
                {
                    await context.Connection.CloseAsync();
                }
                context.Connection?.Dispose();
                context.DbTransaction?.Dispose();
            }

            // Remove lock
            if (_transactionLocks.TryRemove(transactionId, out var lockObj))
            {
                lockObj.Dispose();
            }

            _logger.LogDebug(
                "🧹 [Transaction {TransactionId}] Cleaned up",
                transactionId);
        }

        #endregion
    }

    /// <summary>
    /// Custom exception for transaction errors
    /// </summary>
    public class TransactionException : Exception
    {
        public TransactionException(string message) : base(message) { }
        public TransactionException(string message, Exception inner) : base(message, inner) { }
    }
}
