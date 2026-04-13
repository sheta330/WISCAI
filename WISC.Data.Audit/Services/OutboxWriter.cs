using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace WISC.Data.Audit
{
    /// <summary>
    /// Outbox Writer - Save audit payloads to TransactionOutbox
    /// Zero configuration - uses Khaled's defaults
    /// </summary>
    public class OutboxWriter : IOutboxWriter
    {
        private readonly ILogger<OutboxWriter>? _logger;
        private readonly string _outboxTable;

        public OutboxWriter(ILogger<OutboxWriter>? logger = null, string? outboxTable = null)
        {
            _logger = logger;
            // Use Khaled's default if not specified
            _outboxTable = outboxTable ?? KhaledDefaults.OutboxTable;
        }

        /// <summary>
        /// Write audit payload to outbox using Khaled's default table
        /// </summary>
        public async Task<Guid?> WriteAsync(
            DbConnection connection,
            AuditPayload payload,
            CancellationToken cancellationToken = default)
        {
            var outboxId = Guid.NewGuid();

            try
            {
                if (connection.State != ConnectionState.Open)
                    await connection.OpenAsync(cancellationToken);

                var sql = BuildInsertSql();

                using var command = connection.CreateCommand();
                command.CommandText = sql;
                command.CommandType = CommandType.Text;

                // Add all parameters
                AddParameter(command, "@Id", outboxId);
                AddParameter(command, "@TransactionId", payload.TransactionId);
                AddParameter(command, "@DatabaseId", (object?)payload.DatabaseId ?? DBNull.Value);
                AddParameter(command, "@UserId", (object?)payload.UserId ?? DBNull.Value);
                AddParameter(command, "@UserName", (object?)payload.UserName ?? DBNull.Value);
                AddParameter(command, "@ClientIp", (object?)payload.ClientIp ?? DBNull.Value);
                AddParameter(command, "@UserRequest", Truncate(payload.UserRequest, 1000));
                AddParameter(command, "@GeneratedSql", Truncate(payload.GeneratedSql, 4000));
                AddParameter(command, "@DetectedIntent", (object?)payload.DetectedIntent ?? DBNull.Value);
                AddParameter(command, "@OperationType", (object?)payload.OperationType ?? DBNull.Value);
                AddParameter(command, "@TableName", (object?)payload.TableName ?? DBNull.Value);
                AddParameter(command, "@AffectedRows", (object?)payload.AffectedRows ?? DBNull.Value);
                AddParameter(command, "@Success", payload.Success);
                AddParameter(command, "@ErrorMessage", Truncate(payload.ErrorMessage, 2000));
                AddParameter(command, "@ProcessingTimeMs", payload.ProcessingTimeMs);
                AddParameter(command, "@CreatedAt", KhaledDefaults.GetTimestamp()); // Khaled's Standard
                AddParameter(command, "@Status", (int)OutboxStatus.Pending);
                AddParameter(command, "@RetryCount", 0);
                AddParameter(command, "@CorrelationId", outboxId.ToString()[..8]);

                await command.ExecuteNonQueryAsync(cancellationToken);

                _logger?.LogDebug("Outbox entry created | Id: {OutboxId} | Table: {Table}", 
                    outboxId, _outboxTable);

                return outboxId;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to write to outbox {Table} | Transaction: {TransactionId}", 
                    _outboxTable, payload.TransactionId);
                return null;
            }
        }

        /// <summary>
        /// Write raw JSON directly (most flexible!)
        /// </summary>
        public async Task<Guid?> WriteJsonAsync(
            DbConnection connection,
            string jsonPayload,
            string payloadType,
            CancellationToken cancellationToken = default)
        {
            var outboxId = Guid.NewGuid();

            try
            {
                if (connection.State != ConnectionState.Open)
                    await connection.OpenAsync(cancellationToken);

                // Store JSON in ExtensionJson field or serialize differently
                var sql = $@"
                    INSERT INTO {_outboxTable} (
                        Id, TransactionId, UserRequest, GeneratedSql, Success,
                        CreatedAt, Status, RetryCount, CorrelationId)
                    VALUES (
                        @Id, @TransactionId, @UserRequest, @GeneratedSql, @Success,
                        @CreatedAt, @Status, @RetryCount, @CorrelationId)";

                using var command = connection.CreateCommand();
                command.CommandText = sql;

                AddParameter(command, "@Id", outboxId);
                AddParameter(command, "@TransactionId", Guid.NewGuid());
                AddParameter(command, "@UserRequest", $"JSON_PAYLOAD:{payloadType}");
                AddParameter(command, "@GeneratedSql", Truncate(jsonPayload, 4000));
                AddParameter(command, "@Success", true);
                AddParameter(command, "@CreatedAt", KhaledDefaults.GetTimestamp());
                AddParameter(command, "@Status", (int)OutboxStatus.Pending);
                AddParameter(command, "@RetryCount", 0);
                AddParameter(command, "@CorrelationId", outboxId.ToString()[..8]);

                await command.ExecuteNonQueryAsync(cancellationToken);

                return outboxId;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to write JSON to outbox");
                return null;
            }
        }

        /// <summary>
        /// Write minimal entry
        /// </summary>
        public async Task<Guid?> WriteMinimalAsync(
            DbConnection connection,
            Guid transactionId,
            string userRequest,
            string jsonPayload,
            CancellationToken cancellationToken = default)
        {
            var minimalPayload = new AuditPayload
            {
                TransactionId = transactionId,
                UserRequest = userRequest,
                Success = true,
                ExtensionJson = jsonPayload,
                CreatedAt = KhaledDefaults.GetTimestamp()
            };

            return await WriteAsync(connection, minimalPayload, cancellationToken);
        }

        /// <summary>
        /// Write batch
        /// </summary>
        public async Task<IReadOnlyList<Guid>> WriteBatchAsync(
            DbConnection connection,
            BatchAuditPayload batch,
            CancellationToken cancellationToken = default)
        {
            var results = new List<Guid>();

            foreach (var item in batch.Items)
            {
                var id = await WriteAsync(connection, item, cancellationToken);
                if (id.HasValue)
                    results.Add(id.Value);
            }

            return results;
        }

        private string BuildInsertSql()
        {
            return $@"
                INSERT INTO {_outboxTable} (
                    Id, TransactionId, DatabaseId, UserId, UserName, ClientIp,
                    UserRequest, GeneratedSql, DetectedIntent, OperationType, TableName,
                    AffectedRows, Success, ErrorMessage, ProcessingTimeMs,
                    CreatedAt, Status, RetryCount, CorrelationId)
                VALUES (
                    @Id, @TransactionId, @DatabaseId, @UserId, @UserName, @ClientIp,
                    @UserRequest, @GeneratedSql, @DetectedIntent, @OperationType, @TableName,
                    @AffectedRows, @Success, @ErrorMessage, @ProcessingTimeMs,
                    @CreatedAt, @Status, @RetryCount, @CorrelationId)";
        }

        private void AddParameter(DbCommand command, string name, object value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        private string Truncate(string? value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
                return "";
            return value.Length > maxLength ? value.Substring(0, maxLength) : value;
        }
    }
}
