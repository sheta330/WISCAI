using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace WISC.Data.Audit
{
    /// <summary>
    /// Audit Service - Public Interface
    /// Zero configuration required - uses Khaled's defaults
    /// </summary>

    // ═════════════════════════════════════════════════════════════════
    // 1. AUDIT PAYLOAD BUILDER - Generate JSON WITHOUT saving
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

    /// <summary>
    /// Query Audit Builder - Fluent interface
    /// </summary>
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

    /// <summary>
    /// Action Audit Builder - Fluent interface for DML operations
    /// </summary>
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

    /// <summary>
    /// Batch Audit Builder
    /// </summary>
    public interface IBatchAuditBuilder
    {
        IBatchAuditBuilder Add(AuditPayload payload);
        IBatchAuditBuilder AddRange(IEnumerable<AuditPayload> payloads);
        BatchAuditPayload Build();
    }

    // ═════════════════════════════════════════════════════════════════
    // 2. OUTBOX WRITER - Save ANY payload to TransactionOutbox
    // ═════════════════════════════════════════════════════════════════
    public interface IOutboxWriter
    {
        /// <summary>
        /// Save a pre-built AuditPayload to outbox
        /// Uses Khaled's default: TransactionOutbox table
        /// </summary>
        Task<Guid?> WriteAsync(
            DbConnection connection,
            AuditPayload payload,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Save raw JSON string directly (most flexible!)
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
        Task<AuditPayload?> GetByIdAsync(Guid auditId, DbConnection connection);
        Task<IReadOnlyList<AuditPayload>> SearchAsync(AuditSearchCriteria criteria, DbConnection connection);
        Task<IReadOnlyList<AuditPayload>> GetTransactionTrailAsync(Guid transactionId, DbConnection connection);
        Task<IReadOnlyList<AuditPayload>> GetUserActivityAsync(Guid userId, int limit = 100, DbConnection? connection = null);
    }

    // ═════════════════════════════════════════════════════════════════
    // 4. OUTBOX PROCESSOR - Background processing
    // ═════════════════════════════════════════════════════════════════
    public interface IOutboxProcessor
    {
        Task<bool> ProcessOneAsync(DbConnection connection, CancellationToken cancellationToken = default);
        Task<int> ProcessBatchAsync(DbConnection connection, int batchSize = 50, CancellationToken cancellationToken = default);
        Task<OutboxStatistics> GetStatisticsAsync(DbConnection connection);
    }

    // ═════════════════════════════════════════════════════════════════
    // 5. HIGH-LEVEL AUDIT SERVICE
    // ═════════════════════════════════════════════════════════════════
    public interface IAuditService
    {
        /// <summary>
        /// Log a query (SELECT) operation
        /// </summary>
        Task<Guid> LogQueryAsync(
            Guid? databaseId,
            string userRequest,
            string? generatedSql,
            string? detectedIntent,
            bool success,
            string? errorMessage = null,
            long processingTimeMs = 0,
            bool wasRetried = false,
            int retryCount = 0);

        /// <summary>
        /// Log an action (INSERT/UPDATE/DELETE) with row-level details
        /// </summary>
        Task<Guid> LogActionAsync(
            Guid? databaseId,
            string userRequest,
            string? generatedSql,
            string? detectedIntent,
            string operationType,
            string tableName,
            int affectedRows,
            RowChangePayload? rowPayload,
            bool success,
            string? transactionId = null,
            string? errorMessage = null,
            long processingTimeMs = 0);

        /// <summary>
        /// Get statistics
        /// </summary>
        Task<AuditStatistics> GetStatisticsAsync(DateTime? fromDate = null, DateTime? toDate = null);
    }
}
