using System;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// Outbox Pattern Implementation for Transaction-Audit Atomicity
    /// Ensures audit events are written in the same transaction as business data
    /// </summary>
    public class TransactionOutbox
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        
        /// <summary>
        /// The transaction ID that this outbox entry belongs to
        /// </summary>
        public Guid TransactionId { get; set; }
        
        /// <summary>
        /// Target database where the business operation occurred
        /// </summary>
        public Guid? DatabaseId { get; set; }
        
        /// <summary>
        /// User who initiated the operation
        /// </summary>
        public Guid? UserId { get; set; }
        
        /// <summary>
        /// User name for audit trail
        /// </summary>
        public string? UserName { get; set; }
        
        /// <summary>
        /// Client IP address
        /// </summary>
        public string? ClientIp { get; set; }
        
        /// <summary>
        /// Original user request/query
        /// </summary>
        public string UserRequest { get; set; } = string.Empty;
        
        /// <summary>
        /// Generated SQL that was executed
        /// </summary>
        public string? GeneratedSql { get; set; }
        
        /// <summary>
        /// Detected intent (INSERT, UPDATE, DELETE)
        /// </summary>
        public string? DetectedIntent { get; set; }
        
        /// <summary>
        /// Operation type for row-level audit
        /// </summary>
        public string? OperationType { get; set; }
        
        /// <summary>
        /// Target table name
        /// </summary>
        public string? TableName { get; set; }
        
        /// <summary>
        /// Number of rows affected
        /// </summary>
        public int? AffectedRows { get; set; }
        
        /// <summary>
        /// JSON payload for row-level audit (before/after snapshots)
        /// </summary>
        public string? JsonPayload { get; set; }
        
        /// <summary>
        /// Whether the operation succeeded
        /// </summary>
        public bool Success { get; set; }
        
        /// <summary>
        /// Error message if operation failed
        /// </summary>
        public string? ErrorMessage { get; set; }
        
        /// <summary>
        /// Processing time in milliseconds
        /// </summary>
        public long ProcessingTimeMs { get; set; }
        
        /// <summary>
        /// When the outbox entry was created
        /// </summary>
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        
        /// <summary>
        /// When the outbox entry was processed to audit log
        /// </summary>
        public DateTime? ProcessedAt { get; set; }
        
        /// <summary>
        /// Number of retry attempts for processing
        /// </summary>
        public int RetryCount { get; set; } = 0;
        
        /// <summary>
        /// Processing status
        /// </summary>
        public OutboxStatus Status { get; set; } = OutboxStatus.Pending;
        
        /// <summary>
        /// Error message from last processing attempt
        /// </summary>
        public string? ProcessingError { get; set; }
        
        /// <summary>
        /// Correlation ID for tracking across services
        /// </summary>
        public string? CorrelationId { get; set; }
    }
    
    /// <summary>
    /// Outbox entry processing status
    /// </summary>
    public enum OutboxStatus
    {
        Pending = 0,
        Processing = 1,
        Completed = 2,
        Failed = 3,
        DeadLetter = 4
    }
}
