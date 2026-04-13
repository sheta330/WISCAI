using System.Threading.Tasks;

namespace Wisc.Mind.DynamicAgents.Rag.Interfaces
{
    public class RagRequest
    {
        public string Speech { get; set; } = string.Empty;
        public Guid DatabaseId { get; set; }
        public string DbType { get; set; } = "SQLServer";
        public string? ConnectionString { get; set; }

        // Phase 2-B: Action Intent Support
        public Guid? UserId { get; set; }
        public bool IsDryRun { get; set; } = false; // Preview mode for DML operations
        public bool RequireConfirmation { get; set; } = true; // Require user confirmation for destructive ops
    }

    public class RagResult
    {
        public bool Success { get; set; }
        public string GeneratedSql { get; set; } = string.Empty;
        public string Explanation { get; set; } = string.Empty;
        public string DetectedIntent { get; set; } = string.Empty;
        public ValidationResult Validation { get; set; } = new();
        public List<string> RelevantTables { get; set; } = new();
        public long ProcessingTimeMs { get; set; }
        public int TokenCount { get; set; }

        // Self-correction tracking fields
        public bool WasRetried { get; set; }
        public string? OriginalSql { get; set; }
        public string? ErrorMessage { get; set; }
        public int RetryCount { get; set; }

        // Phase 2-B: Action Execution Results
        public bool IsActionIntent { get; set; } // INSERT, UPDATE, DELETE detected
        public bool IsDryRun { get; set; } // Was this a preview execution?
        public TransactionSummary? TransactionSummary { get; set; } // Execution details
        public ExecutionPreview? Preview { get; set; } // Dry-run impact preview
    }

    /// <summary>
    /// Phase 2-B: Transaction execution summary for UI display
    /// </summary>
    public class TransactionSummary
    {
        public Guid? TransactionId { get; set; }
        public bool Executed { get; set; }
        public bool Committed { get; set; }
        public bool RolledBack { get; set; }
        public int TotalSteps { get; set; }
        public int SuccessfulSteps { get; set; }
        public int FailedSteps { get; set; }
        public int TotalAffectedRows { get; set; }
        public long ExecutionTimeMs { get; set; }
        public string? StatusMessage { get; set; }
        public List<StepSummary> Steps { get; set; } = new();
    }

    /// <summary>
    /// Phase 2-B: Individual step summary
    /// </summary>
    public class StepSummary
    {
        public int StepNumber { get; set; }
        public string? Description { get; set; }
        public string? Sql { get; set; }
        public int AffectedRows { get; set; }
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
    }

    /// <summary>
    /// Phase 2-B: Execution preview for dry-run mode
    /// </summary>
    public class ExecutionPreview
    {
        public bool CanPreview { get; set; }
        public int EstimatedAffectedRows { get; set; }
        public string Description { get; set; } = string.Empty;
        public string RiskLevel { get; set; } = "Unknown";
        public List<string> TablesAffected { get; set; } = new();
    }

    public interface IRagOrchestrator
    {
        Task<RagResult> ProcessAsync(RagRequest request);

        /// <summary>
        /// Process a request with explicit correction based on failed SQL and error message
        /// </summary>
        Task<RagResult> ProcessWithCorrectionAsync(RagRequest request, string failedSql, string errorMessage);
    }
}
