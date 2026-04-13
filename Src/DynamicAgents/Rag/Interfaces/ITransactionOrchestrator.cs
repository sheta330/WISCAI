using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Wisc.Mind.DynamicAgents.Rag.Models;

namespace Wisc.Mind.DynamicAgents.Rag.Interfaces
{
    /// <summary>
    /// Phase 2: Transaction Orchestrator Interface
    /// Manages atomic execution of multi-step DML operations
    /// All-or-Nothing guarantee for AI-driven ERP operations
    /// </summary>
    public interface ITransactionOrchestrator
    {
        /// <summary>
        /// Begin a new transaction scope for multi-step operations
        /// </summary>
        /// <param name="connectionString">Target database connection string</param>
        /// <param name="operationType">Type of operation (INSERT, UPDATE, DELETE, MIXED)</param>
        /// <param name="userId">User initiating the transaction</param>
        /// <param name="sessionId">AI session identifier</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Transaction context with ID for tracking</returns>
        Task<TransactionContext> BeginTransactionAsync(
            string connectionString,
            string operationType,
            Guid userId,
            Guid? sessionId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Add a DML operation to the current transaction
        /// </summary>
        /// <param name="transactionId">Active transaction ID</param>
        /// <param name="sql">SQL statement to execute</param>
        /// <param name="parameters">Optional parameters</param>
        /// <param name="description">Human-readable description of the operation</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Operation result with affected rows</returns>
        Task<OperationResult> AddOperationAsync(
            Guid transactionId,
            string sql,
            Dictionary<string, object>? parameters = null,
            string? description = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Commit all operations in the transaction
        /// </summary>
        /// <param name="transactionId">Transaction to commit</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Commit result with summary of all operations</returns>
        Task<CommitResult> CommitAsync(
            Guid transactionId,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Rollback all operations and execute compensating actions if needed
        /// </summary>
        /// <param name="transactionId">Transaction to rollback</param>
        /// <param name="reason">Reason for rollback</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Rollback result with compensation status</returns>
        Task<RollbackResult> RollbackAsync(
            Guid transactionId,
            string reason,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get current transaction status and operation history
        /// </summary>
        /// <param name="transactionId">Transaction to query</param>
        /// <returns>Transaction status with all operations</returns>
        Task<TransactionStatus> GetTransactionStatusAsync(Guid transactionId);

        /// <summary>
        /// Execute a multi-step operation atomically
        /// High-level method that handles Begin -> Operations -> Commit/Rollback
        /// </summary>
        /// <param name="multiStepOperation">Multi-step operation definition</param>
        /// <param name="connectionString">Target database connection</param>
        /// <param name="userId">User initiating the operation</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Execution result with success/failure status</returns>
        Task<MultiStepExecutionResult> ExecuteMultiStepAsync(
            MultiStepOperation multiStepOperation,
            string connectionString,
            Guid userId,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Create a savepoint within the current transaction
        /// Allows partial rollback to a specific point
        /// </summary>
        /// <param name="transactionId">Active transaction</param>
        /// <param name="savepointName">Name for the savepoint</param>
        /// <param name="cancellationToken">Cancellation token</param>
        Task CreateSavepointAsync(
            Guid transactionId,
            string savepointName,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Rollback to a specific savepoint without aborting the entire transaction
        /// </summary>
        /// <param name="transactionId">Active transaction</param>
        /// <param name="savepointName">Savepoint to rollback to</param>
        /// <param name="cancellationToken">Cancellation token</param>
        Task RollbackToSavepointAsync(
            Guid transactionId,
            string savepointName,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Transaction context for tracking an active transaction
    /// </summary>
    public class TransactionContext
    {
        public Guid TransactionId { get; set; } = Guid.NewGuid();
        public Guid UserId { get; set; }
        public Guid? SessionId { get; set; }
        public string OperationType { get; set; } = "UNKNOWN";
        public DateTime StartedAt { get; set; } = DateTime.UtcNow;
        public TransactionState State { get; set; } = TransactionState.Active;
        public DbConnection? Connection { get; set; }
        public DbTransaction? DbTransaction { get; set; }
        public List<OperationStep> Operations { get; set; } = new();
        public string? ConnectionString { get; set; }
        public string? DatabaseType { get; set; }
    }

    /// <summary>
    /// Transaction state enumeration
    /// </summary>
    public enum TransactionState
    {
        Active,
        Committing,
        Committed,
        RollingBack,
        RolledBack,
        Failed,
        Compensating
    }

    /// <summary>
    /// Single operation step within a transaction
    /// </summary>
    public class OperationStep
    {
        public Guid StepId { get; set; } = Guid.NewGuid();
        public int StepNumber { get; set; }
        public string Sql { get; set; } = string.Empty;
        public Dictionary<string, object>? Parameters { get; set; }
        public string? Description { get; set; }
        public DateTime ExecutedAt { get; set; } = DateTime.UtcNow;
        public int AffectedRows { get; set; }
        public OperationState State { get; set; } = OperationState.Pending;
        public string? ErrorMessage { get; set; }
        public string? CompensationSql { get; set; } // SQL to undo this operation
    }

    /// <summary>
    /// Operation state enumeration
    /// </summary>
    public enum OperationState
    {
        Pending,
        Executing,
        Success,
        Failed,
        Compensated
    }

    /// <summary>
    /// Result of a single operation execution
    /// </summary>
    public class OperationResult
    {
        public bool Success { get; set; }
        public Guid StepId { get; set; }
        public int AffectedRows { get; set; }
        public string? ErrorMessage { get; set; }
        public Dictionary<string, object>? OutputParameters { get; set; }
    }

    /// <summary>
    /// Result of transaction commit
    /// </summary>
    public class CommitResult
    {
        public bool Success { get; set; }
        public Guid TransactionId { get; set; }
        public DateTime CommittedAt { get; set; } = DateTime.UtcNow;
        public int TotalOperations { get; set; }
        public int TotalAffectedRows { get; set; }
        public List<OperationSummary> Operations { get; set; } = new();
        public string? ErrorMessage { get; set; }
    }

    /// <summary>
    /// Result of transaction rollback
    /// </summary>
    public class RollbackResult
    {
        public bool Success { get; set; }
        public Guid TransactionId { get; set; }
        public DateTime RolledBackAt { get; set; } = DateTime.UtcNow;
        public string Reason { get; set; } = string.Empty;
        public bool CompensationExecuted { get; set; }
        public List<CompensationResult> Compensations { get; set; } = new();
        public string? ErrorMessage { get; set; }
    }

    /// <summary>
    /// Transaction status for monitoring
    /// </summary>
    public class TransactionStatus
    {
        public Guid TransactionId { get; set; }
        public TransactionState State { get; set; }
        public DateTime StartedAt { get; set; }
        public TimeSpan Duration => DateTime.UtcNow - StartedAt;
        public int CompletedOperations { get; set; }
        public int FailedOperations { get; set; }
        public List<OperationStep> Operations { get; set; } = new();
        public string? CurrentOperation { get; set; }
    }

    /// <summary>
    /// Operation summary for commit result
    /// </summary>
    public class OperationSummary
    {
        public Guid StepId { get; set; }
        public int StepNumber { get; set; }
        public string? Description { get; set; }
        public int AffectedRows { get; set; }
        public TimeSpan ExecutionTime { get; set; }
    }

    /// <summary>
    /// Compensation execution result
    /// </summary>
    public class CompensationResult
    {
        public Guid StepId { get; set; }
        public bool Success { get; set; }
        public string? CompensationSql { get; set; }
        public string? ErrorMessage { get; set; }
    }

    /// <summary>
    /// Result of multi-step operation execution
    /// </summary>
    public class MultiStepExecutionResult
    {
        public bool Success { get; set; }
        public Guid TransactionId { get; set; }
        public bool Committed { get; set; }
        public bool RolledBack { get; set; }
        public string? FailureReason { get; set; }
        public int StepsTotal { get; set; }
        public int StepsSuccessful { get; set; }
        public int StepsFailed { get; set; }
        public int TotalAffectedRows { get; set; }
        public List<OperationStep> ExecutedSteps { get; set; } = new();
        public RollbackResult? RollbackDetails { get; set; }
        /// <summary>
        /// Outbox entry ID for audit trail tracking (CRIT-2)
        /// </summary>
        public Guid? AuditLogId { get; set; }
        /// <summary>
        /// Warning message for non-critical failures (e.g., audit logging delayed)
        /// </summary>
        public string? WarningMessage { get; set; }
    }
}
