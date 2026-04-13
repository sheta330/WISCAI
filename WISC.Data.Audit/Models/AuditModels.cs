using System;
using System.Collections.Generic;

namespace WISC.Data.Audit
{
    /// <summary>
    /// Audit Payload - Core data model
    /// </summary>
    public class AuditPayload
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid TransactionId { get; set; }
        public Guid? DatabaseId { get; set; }
        public Guid? UserId { get; set; }
        public string? UserName { get; set; }
        public string? ClientIp { get; set; }
        public string UserRequest { get; set; } = "";
        public string? GeneratedSql { get; set; }
        public string? DetectedIntent { get; set; }
        public string? OperationType { get; set; }
        public string? TableName { get; set; }
        public int? AffectedRows { get; set; }
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
        public long ProcessingTimeMs { get; set; }
        
        // Khaled's Standard: Always use DateTime.UtcNow
        public DateTime CreatedAt { get; set; } = KhaledDefaults.GetTimestamp();

        // Row-level payload for undo support
        public RowChangePayload? RowPayload { get; set; }

        // RLS context
        public RlsAuditContext? RlsContext { get; set; }

        // Extension for custom data
        public string? ExtensionJson { get; set; }

        /// <summary>
        /// Serialize to JSON
        /// </summary>
        public string ToJson()
        {
            return System.Text.Json.JsonSerializer.Serialize(this, new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                WriteIndented = true
            });
        }
    }

    /// <summary>
    /// Row Change Payload - For undo/replay functionality
    /// </summary>
    public class RowChangePayload
    {
        public string Operation { get; set; } = ""; // INSERT, UPDATE, DELETE
        public string TableName { get; set; } = "";
        public Dictionary<string, object>? BeforeValues { get; set; }
        public Dictionary<string, object>? AfterValues { get; set; }
        public Dictionary<string, object> PrimaryKeys { get; set; } = new();

        public string ToJson()
        {
            return System.Text.Json.JsonSerializer.Serialize(this, new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                WriteIndented = true
            });
        }
    }

    /// <summary>
    /// RLS Audit Context
    /// </summary>
    public class RlsAuditContext
    {
        public Guid? TenantId { get; set; }
        public bool RlsApplied { get; set; }
        public List<string> ProtectedTables { get; set; } = new();
    }

    /// <summary>
    /// Batch Audit Payload
    /// </summary>
    public class BatchAuditPayload
    {
        public Guid BatchId { get; set; } = Guid.NewGuid();
        public List<AuditPayload> Items { get; set; } = new();
        public int TotalCount => Items.Count;
    }

    /// <summary>
    /// Audit Payload Values - For raw building
    /// </summary>
    public class AuditPayloadValues
    {
        public Guid TransactionId { get; set; }
        public string UserRequest { get; set; } = "";
        public Guid? UserId { get; set; }
        public string? GeneratedSql { get; set; }
        public bool Success { get; set; }
        public long ProcessingTimeMs { get; set; }
        public string? OperationType { get; set; }
        public string? TableName { get; set; }
        public int? AffectedRows { get; set; }
    }

    /// <summary>
    /// Audit Search Criteria
    /// </summary>
    public class AuditSearchCriteria
    {
        public Guid? UserId { get; set; }
        public Guid? DatabaseId { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string? OperationType { get; set; }
        public string? TableName { get; set; }
        public bool? SuccessOnly { get; set; }
        public int Limit { get; set; } = 100;
        public int Offset { get; set; } = 0;
    }

    /// <summary>
    /// Outbox Statistics
    /// </summary>
    public class OutboxStatistics
    {
        public int Pending { get; set; }
        public int Processing { get; set; }
        public int Completed { get; set; }
        public int Failed { get; set; }
        public int DeadLetter { get; set; }
        public int Total => Pending + Processing + Completed + Failed + DeadLetter;
        public bool RequiresAttention => Pending > KhaledDefaults.AlertThreshold || DeadLetter > 0;
    }

    /// <summary>
    /// Audit Statistics
    /// </summary>
    public class AuditStatistics
    {
        public int TotalQueries { get; set; }
        public int TotalActions { get; set; }
        public int Successful { get; set; }
        public int Failed { get; set; }
        public double AverageProcessingTimeMs { get; set; }
        public Dictionary<string, int> OperationsByType { get; set; } = new();
        public Dictionary<string, int> OperationsByTable { get; set; } = new();
    }

    /// <summary>
    /// Outbox Entry - Entity for database
    /// </summary>
    public class TransactionOutbox
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid TransactionId { get; set; }
        public Guid? DatabaseId { get; set; }
        public Guid? UserId { get; set; }
        public string? UserName { get; set; }
        public string? ClientIp { get; set; }
        public string UserRequest { get; set; } = "";
        public string? GeneratedSql { get; set; }
        public string? DetectedIntent { get; set; }
        public string? OperationType { get; set; }
        public string? TableName { get; set; }
        public int? AffectedRows { get; set; }
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
        public long ProcessingTimeMs { get; set; }
        public DateTime CreatedAt { get; set; } = KhaledDefaults.GetTimestamp();
        public DateTime? ProcessedAt { get; set; }
        public int RetryCount { get; set; }
        public OutboxStatus Status { get; set; } = OutboxStatus.Pending;
        public string? ProcessingError { get; set; }
        public string? CorrelationId { get; set; }
    }

    /// <summary>
    /// Outbox Status Enum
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
