using Wisc.Mind.DynamicAgents.Rag.Interfaces;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// سجل تدقيق للاستعلام
    /// Task 9: Audit Trail
    /// Phase 3-2: Row-Level Audit with JsonPayload for Undo foundation
    /// </summary>
    public class QueryAuditLog
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid? DatabaseId { get; set; }
        public Guid? UserId { get; set; }
        public string? UserName { get; set; }
        public string? ClientIp { get; set; }
        public string UserRequest { get; set; } = string.Empty;
        public string? GeneratedSql { get; set; }
        public string? DetectedIntent { get; set; }
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
        public long ProcessingTimeMs { get; set; }
        public int TokenCount { get; set; }
        public bool WasRetried { get; set; }
        public int RetryCount { get; set; }
        public DateTime ExecutedAt { get; set; } = DateTime.UtcNow;

        // Phase 3-2: Row-Level Audit Fields (Undo Foundation)
        public string? JsonPayload { get; set; } // JSON snapshot of affected rows (PKs + changed values)
        public string? OperationType { get; set; } // INSERT, UPDATE, DELETE
        public string? TableName { get; set; } // Target table
        public int? AffectedRows { get; set; } // Number of rows affected
        public string? TransactionId { get; set; } // Link to transaction
    }

    /// <summary>
    /// Phase 3-2: Row-level audit payload structure
    /// </summary>
    public class RowLevelAuditPayload
    {
        public string OperationType { get; set; } = string.Empty; // UPDATE, DELETE
        public string TableName { get; set; } = string.Empty;
        public List<AffectedRow> AffectedRows { get; set; } = new();
        public string? BeforeImage { get; set; } // JSON before change
        public string? AfterImage { get; set; } // JSON after change (for UPDATE)
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Phase 3-2: Individual affected row details
    /// </summary>
    public class AffectedRow
    {
        public Dictionary<string, object> PrimaryKeys { get; set; } = new();
        public Dictionary<string, object>? ChangedColumns { get; set; }
        public string? RowHash { get; set; } // For integrity verification
    }

    /// <summary>
    /// خدمة تسجيل تدقيق الاستعلامات
    /// Task 9: Audit Trail
    /// Phase 3-2: Row-Level Audit Support
    /// </summary>
    public interface IAuditService
    {
        /// <summary>
        /// تسجيل استعلام جديد
        /// </summary>
        Task<Guid> LogQueryAsync(
            Guid? databaseId,
            string userRequest,
            string? generatedSql,
            string? detectedIntent,
            bool success,
            string? errorMessage = null,
            long processingTimeMs = 0,
            int tokenCount = 0,
            bool wasRetried = false,
            int retryCount = 0);

        /// <summary>
        /// Phase 3-2: Log DML action with row-level audit payload (Undo Foundation)
        /// </summary>
        Task<Guid> LogActionAsync(
            Guid? databaseId,
            string userRequest,
            string? generatedSql,
            string? detectedIntent,
            string operationType, // INSERT, UPDATE, DELETE
            string tableName,
            int affectedRows,
            RowLevelAuditPayload? jsonPayload, // Before/After snapshots for Undo
            bool success,
            string? transactionId = null,
            string? errorMessage = null,
            long processingTimeMs = 0);

        /// <summary>
        /// الحصول على سجل تدقيق حسب المعرف
        /// </summary>
        Task<QueryAuditLog?> GetAuditLogAsync(Guid auditId);

        /// <summary>
        /// البحث في سجلات التدقيق
        /// </summary>
        Task<List<QueryAuditLog>> SearchAuditLogsAsync(
            Guid? databaseId = null,
            Guid? userId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            bool? success = null,
            int pageSize = 50,
            int pageNumber = 1);

        /// <summary>
        /// الحصول على إحصائيات الاستخدام
        /// </summary>
        Task<AuditStatistics> GetStatisticsAsync(DateTime? fromDate = null, DateTime? toDate = null);

        /// <summary>
        /// Phase 3-2: Get audit logs with row-level data for undo operations
        /// </summary>
        Task<List<QueryAuditLog>> GetActionLogsForUndoAsync(
            string tableName,
            DateTime fromDate,
            string? operationType = null);
    }

    /// <summary>
    /// إحصائيات التدقيق
    /// </summary>
    public class AuditStatistics
    {
        public int TotalQueries { get; set; }
        public int SuccessfulQueries { get; set; }
        public int FailedQueries { get; set; }
        public double SuccessRate { get; set; }
        public long AverageProcessingTimeMs { get; set; }
        public long TotalTokensUsed { get; set; }
        public int UniqueUsers { get; set; }
        public int UniqueDatabases { get; set; }
    }
}
