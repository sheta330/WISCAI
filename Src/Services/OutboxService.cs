using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Domain.Entities;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// Module 1: The Audit Guard (Outbox Pattern) - DECOUPLED VERSION
    /// Fully decoupled from EF Core - works with any DbConnection
    /// Ensures audit trail is immutable and captured even if AI logic fails
    /// </summary>
    public interface IOutboxService
    {
        /// <summary>
        /// Write audit event to outbox using raw DbConnection (decoupled from EF Core)
        /// </summary>
        Task<Guid?> WriteToOutboxAsync(
            DbConnection connection,
            TransactionOutbox entry,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Process pending outbox entries (can be called from BackgroundService or external process)
        /// </summary>
        Task<int> ProcessOutboxBatchAsync(
            DbConnection connection,
            Func<TransactionOutbox, Task<bool>> auditHandler,
            int batchSize = 50,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get outbox statistics
        /// </summary>
        Task<OutboxStatistics> GetStatisticsAsync(DbConnection connection, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// DECOUPLED: Outbox Service implementation that only requires DbConnection
    /// Can work with SQL Server, PostgreSQL, Oracle, or any ADO.NET provider
    /// </summary>
    public class OutboxService : IOutboxService
    {
        private readonly ILogger<OutboxService> _logger;
        private const int MaxRetries = 5;

        public OutboxService(ILogger<OutboxService> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Write audit event to outbox - IMMUTABLE, ALWAYS SUCCEEDS OR FAILS LOUDLY
        /// This is the CRITICAL path - even if AI logic fails, this audit record must persist
        /// </summary>
        public async Task<Guid?> WriteToOutboxAsync(
            DbConnection connection,
            TransactionOutbox entry,
            CancellationToken cancellationToken = default)
        {
            var outboxId = Guid.NewGuid();
            var correlationId = outboxId.ToString()[..8];

            try
            {
                // Ensure connection is open
                if (connection.State != ConnectionState.Open)
                    await connection.OpenAsync(cancellationToken);

                // Detect database type from connection
                var dbType = DetectDatabaseType(connection);

                // Use raw SQL for maximum compatibility across database types
                var sql = GetInsertSql(dbType);

                using var command = connection.CreateCommand();
                command.CommandText = sql;
                command.CommandType = CommandType.Text;

                // Add parameters
                AddParameter(command, "@Id", outboxId);
                AddParameter(command, "@TransactionId", entry.TransactionId);
                AddParameter(command, "@DatabaseId", (object?)entry.DatabaseId ?? DBNull.Value);
                AddParameter(command, "@UserId", (object?)entry.UserId ?? DBNull.Value);
                AddParameter(command, "@UserName", (object?)entry.UserName ?? DBNull.Value);
                AddParameter(command, "@ClientIp", (object?)entry.ClientIp ?? DBNull.Value);
                AddParameter(command, "@UserRequest", entry.UserRequest.Length > 1000 ? entry.UserRequest[..1000] : entry.UserRequest);
                AddParameter(command, "@GeneratedSql", (object?)(entry.GeneratedSql?.Length > 4000 ? entry.GeneratedSql[..4000] : entry.GeneratedSql) ?? DBNull.Value);
                AddParameter(command, "@DetectedIntent", (object?)entry.DetectedIntent ?? DBNull.Value);
                AddParameter(command, "@OperationType", (object?)entry.OperationType ?? DBNull.Value);
                AddParameter(command, "@TableName", (object?)entry.TableName ?? DBNull.Value);
                AddParameter(command, "@AffectedRows", entry.AffectedRows ?? 0);
                AddParameter(command, "@JsonPayload", (object?)entry.JsonPayload ?? DBNull.Value);
                AddParameter(command, "@Success", entry.Success);
                AddParameter(command, "@ErrorMessage", (object?)(entry.ErrorMessage?.Length > 2000 ? entry.ErrorMessage[..2000] : entry.ErrorMessage) ?? DBNull.Value);
                AddParameter(command, "@ProcessingTimeMs", entry.ProcessingTimeMs);
                AddParameter(command, "@CreatedAt", DateTime.UtcNow);
                AddParameter(command, "@Status", (int)OutboxStatus.Pending);
                AddParameter(command, "@RetryCount", 0);
                AddParameter(command, "@CorrelationId", correlationId);

                await command.ExecuteNonQueryAsync(cancellationToken);

                _logger.LogDebug(
                    "[{CorrelationId}] 📦 Outbox entry created | Id: {OutboxId} | Transaction: {TransactionId}",
                    correlationId, outboxId, entry.TransactionId);

                return outboxId;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "[{CorrelationId}] ❌ CRITICAL: Failed to write to outbox | Transaction: {TransactionId} | Error: {Error}",
                    correlationId, entry.TransactionId, ex.Message);
                // Return null to indicate failure - caller must handle Ghost Transaction risk
                return null;
            }
        }

        /// <summary>
        /// Process pending outbox entries - DECOUPLED from EF Core
        /// </summary>
        public async Task<int> ProcessOutboxBatchAsync(
            DbConnection connection,
            Func<TransactionOutbox, Task<bool>> auditHandler,
            int batchSize = 50,
            CancellationToken cancellationToken = default)
        {
            if (connection.State != ConnectionState.Open)
                await connection.OpenAsync(cancellationToken);

            var dbType = DetectDatabaseType(connection);
            var processedCount = 0;

            // Get pending entries
            var pendingEntries = await GetPendingEntriesAsync(connection, dbType, batchSize, cancellationToken);

            foreach (var entry in pendingEntries)
            {
                try
                {
                    // Mark as processing
                    await UpdateEntryStatusAsync(connection, dbType, entry.Id, OutboxStatus.Processing, entry.RetryCount + 1, null, cancellationToken);

                    // Call the audit handler (external service)
                    var success = await auditHandler(entry);

                    if (success)
                    {
                        // Mark as completed
                        await UpdateEntryStatusAsync(connection, dbType, entry.Id, OutboxStatus.Completed, entry.RetryCount + 1, null, cancellationToken);
                        processedCount++;

                        _logger.LogDebug("✅ Outbox entry {EntryId} processed successfully", entry.Id);
                    }
                    else
                    {
                        throw new InvalidOperationException("Audit handler returned false");
                    }
                }
                catch (Exception ex)
                {
                    var errorMsg = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                    var newStatus = entry.RetryCount >= MaxRetries ? OutboxStatus.DeadLetter : OutboxStatus.Failed;

                    await UpdateEntryStatusAsync(connection, dbType, entry.Id, newStatus, entry.RetryCount + 1, errorMsg, cancellationToken);

                    if (newStatus == OutboxStatus.DeadLetter)
                    {
                        _logger.LogError(ex, "🚨 Outbox entry {EntryId} moved to DEAD LETTER after {Retries} retries", entry.Id, entry.RetryCount + 1);
                    }
                    else
                    {
                        _logger.LogWarning(ex, "⚠️ Outbox entry {EntryId} failed (attempt {Retry}/{Max})", entry.Id, entry.RetryCount + 1, MaxRetries);
                    }
                }
            }

            return processedCount;
        }

        /// <summary>
        /// Get outbox statistics - DECOUPLED
        /// </summary>
        public async Task<OutboxStatistics> GetStatisticsAsync(DbConnection connection, CancellationToken cancellationToken = default)
        {
            if (connection.State != ConnectionState.Open)
                await connection.OpenAsync(cancellationToken);

            var dbType = DetectDatabaseType(connection);
            var sql = GetStatisticsSql(dbType);

            using var command = connection.CreateCommand();
            command.CommandText = sql;

            var stats = new OutboxStatistics();

            using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var status = (OutboxStatus)reader.GetInt32(0);
                var count = reader.GetInt32(1);

                switch (status)
                {
                    case OutboxStatus.Pending: stats.Pending = count; break;
                    case OutboxStatus.Processing: stats.Processing = count; break;
                    case OutboxStatus.Completed: stats.Completed = count; break;
                    case OutboxStatus.Failed: stats.Failed = count; break;
                    case OutboxStatus.DeadLetter: stats.DeadLetter = count; break;
                }
            }

            stats.Total = stats.Pending + stats.Processing + stats.Completed + stats.Failed + stats.DeadLetter;
            return stats;
        }

        #region Private Helpers

        private string GetInsertSql(string dbType)
        {
            return dbType switch
            {
                "PostgreSQL" => @"
                    INSERT INTO ""TransactionOutboxes"" (
                        ""Id"", ""TransactionId"", ""DatabaseId"", ""UserId"", ""UserName"", ""ClientIp"",
                        ""UserRequest"", ""GeneratedSql"", ""DetectedIntent"", ""OperationType"", ""TableName"",
                        ""AffectedRows"", ""JsonPayload"", ""Success"", ""ErrorMessage"", ""ProcessingTimeMs"",
                        ""CreatedAt"", ""Status"", ""RetryCount"", ""CorrelationId"")
                    VALUES (
                        @Id, @TransactionId, @DatabaseId, @UserId, @UserName, @ClientIp,
                        @UserRequest, @GeneratedSql, @DetectedIntent, @OperationType, @TableName,
                        @AffectedRows, @JsonPayload, @Success, @ErrorMessage, @ProcessingTimeMs,
                        @CreatedAt, @Status, @RetryCount, @CorrelationId)",

                _ => @"
                    INSERT INTO TransactionOutboxes (
                        Id, TransactionId, DatabaseId, UserId, UserName, ClientIp,
                        UserRequest, GeneratedSql, DetectedIntent, OperationType, TableName,
                        AffectedRows, JsonPayload, Success, ErrorMessage, ProcessingTimeMs,
                        CreatedAt, Status, RetryCount, CorrelationId)
                    VALUES (
                        @Id, @TransactionId, @DatabaseId, @UserId, @UserName, @ClientIp,
                        @UserRequest, @GeneratedSql, @DetectedIntent, @OperationType, @TableName,
                        @AffectedRows, @JsonPayload, @Success, @ErrorMessage, @ProcessingTimeMs,
                        @CreatedAt, @Status, @RetryCount, @CorrelationId)"
            };
        }

        private string GetSelectPendingSql(string dbType)
        {
            return dbType switch
            {
                "PostgreSQL" => $@"
                    SELECT ""Id"", ""TransactionId"", ""DatabaseId"", ""UserId"", ""UserName"", ""ClientIp"",
                        ""UserRequest"", ""GeneratedSql"", ""DetectedIntent"", ""OperationType"", ""TableName"",
                        ""AffectedRows"", ""JsonPayload"", ""Success"", ""ErrorMessage"", ""ProcessingTimeMs"",
                        ""CreatedAt"", ""Status"", ""RetryCount"", ""CorrelationId"", ""ProcessedAt"", ""ProcessingError"
                    FROM ""TransactionOutboxes"
                    WHERE ""Status"" IN (0, 3) AND ""RetryCount"" < {MaxRetries}
                    ORDER BY ""CreatedAt""
                    LIMIT @BatchSize",

                _ => $@"
                    SELECT TOP (@BatchSize) 
                        Id, TransactionId, DatabaseId, UserId, UserName, ClientIp,
                        UserRequest, GeneratedSql, DetectedIntent, OperationType, TableName,
                        AffectedRows, JsonPayload, Success, ErrorMessage, ProcessingTimeMs,
                        CreatedAt, Status, RetryCount, CorrelationId, ProcessedAt, ProcessingError
                    FROM TransactionOutboxes
                    WHERE Status IN (0, 3) AND RetryCount < {MaxRetries}
                    ORDER BY CreatedAt"
            };
        }

        private string GetUpdateStatusSql(string dbType)
        {
            return dbType switch
            {
                "PostgreSQL" => @"
                    UPDATE ""TransactionOutboxes"" 
                    SET ""Status"" = @Status, 
                        ""RetryCount"" = @RetryCount, 
                        ""ProcessingError"" = @ProcessingError,
                        ""ProcessedAt"" = CASE WHEN @Status = 2 THEN @ProcessedAt ELSE ""ProcessedAt"" END
                    WHERE ""Id"" = @Id",

                _ => @"
                    UPDATE TransactionOutboxes 
                    SET Status = @Status, 
                        RetryCount = @RetryCount, 
                        ProcessingError = @ProcessingError,
                        ProcessedAt = CASE WHEN @Status = 2 THEN @ProcessedAt ELSE ProcessedAt END
                    WHERE Id = @Id"
            };
        }

        private string GetStatisticsSql(string dbType)
        {
            return dbType switch
            {
                "PostgreSQL" => @"SELECT ""Status"", COUNT(*) FROM ""TransactionOutboxes"" GROUP BY ""Status""",
                _ => @"SELECT Status, COUNT(*) FROM TransactionOutboxes GROUP BY Status"
            };
        }

        private async Task<List<TransactionOutbox>> GetPendingEntriesAsync(DbConnection connection, string dbType, int batchSize, CancellationToken cancellationToken)
        {
            var entries = new List<TransactionOutbox>();
            var sql = GetSelectPendingSql(dbType);

            using var command = connection.CreateCommand();
            command.CommandText = sql;
            AddParameter(command, "@BatchSize", batchSize);

            using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                entries.Add(MapFromReader(reader));
            }

            return entries;
        }

        private async Task UpdateEntryStatusAsync(DbConnection connection, string dbType, Guid id, OutboxStatus status, int retryCount, string? errorMessage, CancellationToken cancellationToken)
        {
            var sql = GetUpdateStatusSql(dbType);

            using var command = connection.CreateCommand();
            command.CommandText = sql;
            AddParameter(command, "@Id", id);
            AddParameter(command, "@Status", (int)status);
            AddParameter(command, "@RetryCount", retryCount);
            AddParameter(command, "@ProcessingError", (object?)errorMessage ?? DBNull.Value);
            AddParameter(command, "@ProcessedAt", status == OutboxStatus.Completed ? (object)DateTime.UtcNow : DBNull.Value);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        private TransactionOutbox MapFromReader(DbDataReader reader)
        {
            return new TransactionOutbox
            {
                Id = reader.GetGuid(0),
                TransactionId = reader.GetGuid(1),
                DatabaseId = reader.IsDBNull(2) ? null : reader.GetGuid(2),
                UserId = reader.IsDBNull(3) ? null : reader.GetGuid(3),
                UserName = reader.IsDBNull(4) ? null : reader.GetString(4),
                ClientIp = reader.IsDBNull(5) ? null : reader.GetString(5),
                UserRequest = reader.GetString(6),
                GeneratedSql = reader.IsDBNull(7) ? null : reader.GetString(7),
                DetectedIntent = reader.IsDBNull(8) ? null : reader.GetString(8),
                OperationType = reader.IsDBNull(9) ? null : reader.GetString(9),
                TableName = reader.IsDBNull(10) ? null : reader.GetString(10),
                AffectedRows = reader.IsDBNull(11) ? null : reader.GetInt32(11),
                JsonPayload = reader.IsDBNull(12) ? null : reader.GetString(12),
                Success = reader.GetBoolean(13),
                ErrorMessage = reader.IsDBNull(14) ? null : reader.GetString(14),
                ProcessingTimeMs = reader.GetInt64(15),
                CreatedAt = reader.GetDateTime(16),
                Status = (OutboxStatus)reader.GetInt32(17),
                RetryCount = reader.GetInt32(18),
                CorrelationId = reader.IsDBNull(19) ? null : reader.GetString(19),
                ProcessedAt = reader.IsDBNull(20) ? null : reader.GetDateTime(20),
                ProcessingError = reader.IsDBNull(21) ? null : reader.GetString(21)
            };
        }

        private void AddParameter(DbCommand command, string name, object value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        private string DetectDatabaseType(DbConnection connection)
        {
            var typeName = connection.GetType().Name.ToLower();
            if (typeName.Contains("npgsql") || typeName.Contains("postgres")) return "PostgreSQL";
            if (typeName.Contains("oracle")) return "Oracle";
            if (typeName.Contains("sqlite")) return "SQLite";
            return "SQLServer";
        }

        #endregion
    }
}
