using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace WISC.Data.Audit
{
    /// <summary>
    /// WISC.Data.Audit - Decoupled Audit System
    /// Build JSON payloads independently from persistence
    /// </summary>

    // ═════════════════════════════════════════════════════════════════
    // 1. AUDIT PAYLOAD BUILDER - Generate JSON without saving
    // ═════════════════════════════════════════════════════════════════
    public interface IAuditPayloadBuilder
    {
        /// <summary>
        /// Start building a query audit payload
        /// </summary>
        IQueryAuditBuilder StartQuery();

        /// <summary>
        /// Start building an action (DML) audit payload
        /// </summary>
        IActionAuditBuilder StartAction();

        /// <summary>
        /// Build from raw values (most flexible)
        /// </summary>
        AuditPayload BuildRaw(AuditPayloadValues values);

        /// <summary>
        /// Create a batch payload builder
        /// </summary>
        IBatchAuditBuilder StartBatch();
    }

    public interface IQueryAuditBuilder
    {
        IQueryAuditBuilder WithUser(Guid userId, string? userName = null);
        IQueryAuditBuilder WithRequest(string userRequest);
        IQueryAuditBuilder WithGeneratedSql(string sql);
        IQueryAuditBuilder WithIntent(string detectedIntent);
        IQueryAuditBuilder WithResult(bool success, string? errorMessage = null);
        IQueryAuditBuilder WithTiming(long processingTimeMs);
        IQueryAuditBuilder WithClientInfo(string? ip = null, string? userAgent = null);
        IQueryAuditBuilder WithDatabase(Guid? databaseId = null);
        AuditPayload Build();
    }

    public interface IActionAuditBuilder
    {
        IActionAuditBuilder WithUser(Guid userId, string? userName = null);
        IActionAuditBuilder WithOperation(string operationType, string tableName);
        IActionAuditBuilder WithSql(string generatedSql);
        IActionAuditBuilder WithAffectedRows(int count);
        IActionAuditBuilder WithBeforeAndAfter(object? beforeState, object? afterState);
        IActionAuditBuilder WithTransaction(Guid transactionId);
        IActionAuditBuilder WithResult(bool success, string? errorMessage = null);
        IActionAuditBuilder WithTiming(long processingTimeMs);
        IActionAuditBuilder WithRlsInfo(Guid? tenantId, bool rlsApplied);
        AuditPayload Build();
    }

    public interface IBatchAuditBuilder
    {
        IBatchAuditBuilder Add(AuditPayload payload);
        IBatchAuditBuilder AddRange(IEnumerable<AuditPayload> payloads);
        BatchAuditPayload Build();
    }

    // ═════════════════════════════════════════════════════════════════
    // 2. OUTBOX WRITER - Save any JSON payload to outbox
    // ═════════════════════════════════════════════════════════════════
    public interface IOutboxWriter
    {
        /// <summary>
        /// Save a pre-built AuditPayload to outbox
        /// </summary>
        Task<Guid?> WriteAsync(
            DbConnection connection,
            AuditPayload payload,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Save raw JSON string directly (most flexible)
        /// </summary>
        Task<Guid?> WriteJsonAsync(
            DbConnection connection,
            string jsonPayload,
            string payloadType,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Save with minimal required fields
        /// </summary>
        Task<Guid?> WriteMinimalAsync(
            DbConnection connection,
            Guid transactionId,
            string userRequest,
            string jsonPayload,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Write batch of payloads
        /// </summary>
        Task<IReadOnlyList<Guid>> WriteBatchAsync(
            DbConnection connection,
            BatchAuditPayload batch,
            CancellationToken cancellationToken = default);
    }

    // ═════════════════════════════════════════════════════════════════
    // 3. AUDIT RETRIEVER - Query audit logs
    // ═════════════════════════════════════════════════════════════════
    public interface IAuditRetriever
    {
        /// <summary>
        /// Get single audit entry by ID
        /// </summary>
        Task<AuditPayload?> GetByIdAsync(Guid auditId, DbConnection connection);

        /// <summary>
        /// Search with flexible criteria
        /// </summary>
        Task<IReadOnlyList<AuditPayload>> SearchAsync(
            AuditSearchCriteria criteria,
            DbConnection connection);

        /// <summary>
        /// Get audit trail for a specific transaction
        /// </summary>
        Task<IReadOnlyList<AuditPayload>> GetTransactionTrailAsync(
            Guid transactionId,
            DbConnection connection);

        /// <summary>
        /// Get recent activity for a user
        /// </summary>
        Task<IReadOnlyList<AuditPayload>> GetUserActivityAsync(
            Guid userId,
            int limit = 100,
            DbConnection? connection = null);
    }

    // ═════════════════════════════════════════════════════════════════
    // 4. OUTBOX PROCESSOR - Background processing
    // ═════════════════════════════════════════════════════════════════
    public interface IOutboxProcessor
    {
        /// <summary>
        /// Process single pending item
        /// </summary>
        Task<bool> ProcessOneAsync(DbConnection connection, CancellationToken cancellationToken = default);

        /// <summary>
        /// Process batch
        /// </summary>
        Task<int> ProcessBatchAsync(
            DbConnection connection,
            int batchSize = 50,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get outbox statistics
        /// </summary>
        Task<OutboxStatistics> GetStatisticsAsync(DbConnection connection);
    }

    // ═════════════════════════════════════════════════════════════════
    // DATA MODELS
    // ═════════════════════════════════════════════════════════════════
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
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Row-level payload for undo support
        public RowChangePayload? RowPayload { get; set; }

        // RLS context
        public RlsAuditContext? RlsContext { get; set; }

        // Raw JSON for extensibility
        public string? ExtensionJson { get; set; }
    }

    public class RowChangePayload
    {
        public string Operation { get; set; } = ""; // INSERT, UPDATE, DELETE
        public string TableName { get; set; } = "";
        public Dictionary<string, object>? BeforeValues { get; set; }
        public Dictionary<string, object>? AfterValues { get; set; }
        public Dictionary<string, object> PrimaryKeys { get; set; } = new();
    }

    public class RlsAuditContext
    {
        public Guid? TenantId { get; set; }
        public bool RlsApplied { get; set; }
        public IReadOnlyList<string> ProtectedTables { get; set; } = Array.Empty<string>();
    }

    public class BatchAuditPayload
    {
        public Guid BatchId { get; set; } = Guid.NewGuid();
        public IReadOnlyList<AuditPayload> Items { get; set; } = Array.Empty<AuditPayload>();
        public int TotalCount => Items.Count;
    }

    public class AuditPayloadValues
    {
        public Guid TransactionId { get; set; }
        public string UserRequest { get; set; } = "";
        public Guid? UserId { get; set; }
        public string? GeneratedSql { get; set; }
        public bool Success { get; set; }
        public long ProcessingTimeMs { get; set; }
        // ... other optional fields
    }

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

    public class OutboxStatistics
    {
        public int Pending { get; set; }
        public int Processing { get; set; }
        public int Completed { get; set; }
        public int Failed { get; set; }
        public int DeadLetter { get; set; }
        public int Total => Pending + Processing + Completed + Failed + DeadLetter;
        public bool RequiresAttention => Pending > 100 || DeadLetter > 0;
    }
}
