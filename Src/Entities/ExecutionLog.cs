using System;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// Execution Logs - Track SQL Generation and Execution Performance
    /// </summary>
    public class ExecutionLog
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid SessionId { get; set; }
        public Guid DatabaseId { get; set; }
        public string GeneratedSql { get; set; } = string.Empty;
        public ExecutionStatus ExecutionStatus { get; set; } = ExecutionStatus.PENDING;
        public int InputTokens { get; set; }
        public int OutputTokens { get; set; }
        public decimal TotalCost { get; set; }
        public bool IsAutoHealed { get; set; } = false;
        public string? ResultPreview { get; set; } // JSON: first 10 rows preview
        public string? ErrorMessage { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ExecutedAt { get; set; }

        // Navigation
        public AiSession Session { get; set; } = null!;
        public DatabasesRegistry Database { get; set; } = null!;
    }

    public enum ExecutionStatus
    {
        PENDING,
        SUCCESS,
        FAILED,
        AUTO_HEALED
    }
}
