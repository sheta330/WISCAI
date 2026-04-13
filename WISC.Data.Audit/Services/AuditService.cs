using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace WISC.Data.Audit
{
    /// <summary>
    /// Audit Service - High-level implementation
    /// Uses Khaled's defaults
    /// </summary>
    public class AuditService : IAuditService
    {
        private readonly ILogger<AuditService>? _logger;
        private readonly IAuditPayloadBuilder _payloadBuilder;

        public AuditService(ILogger<AuditService>? logger = null)
        {
            _logger = logger;
            _payloadBuilder = new AuditPayloadBuilder();
        }

        /// <summary>
        /// Log a query (SELECT) operation
        /// </summary>
        public async Task<Guid> LogQueryAsync(
            Guid? databaseId,
            string userRequest,
            string? generatedSql,
            string? detectedIntent,
            bool success,
            string? errorMessage = null,
            long processingTimeMs = 0,
            bool wasRetried = false,
            int retryCount = 0)
        {
            var payload = _payloadBuilder
                .StartQuery()
                .WithDatabase(databaseId)
                .WithRequest(userRequest)
                .WithGeneratedSql(generatedSql ?? "")
                .WithIntent(detectedIntent ?? "QUERY")
                .WithResult(success, errorMessage)
                .WithTiming(processingTimeMs)
                .Build();

            // In a real implementation, this would save to database
            // For now, we just log and return the ID
            _logger?.LogInformation(
                "Audit Query | Id: {AuditId} | Intent: {Intent} | Success: {Success} | Table: {Table}",
                payload.Id, payload.DetectedIntent, payload.Success, KhaledDefaults.AuditTable);

            await Task.CompletedTask;
            return payload.Id;
        }

        /// <summary>
        /// Log an action (INSERT/UPDATE/DELETE) with row-level details
        /// </summary>
        public async Task<Guid> LogActionAsync(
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
            long processingTimeMs = 0)
        {
            var builder = _payloadBuilder
                .StartAction()
                .WithDatabase(databaseId)
                .WithOperation(operationType, tableName)
                .WithSql(generatedSql ?? "")
                .WithAffectedRows(affectedRows)
                .WithResult(success, errorMessage)
                .WithTiming(processingTimeMs);

            if (!string.IsNullOrEmpty(transactionId) && Guid.TryParse(transactionId, out var txId))
            {
                builder.WithTransaction(txId);
            }

            var payload = builder.Build();

            // Attach row payload if provided
            if (rowPayload != null)
            {
                payload.RowPayload = rowPayload;
            }

            _logger?.LogInformation(
                "Audit Action | Id: {AuditId} | Operation: {Operation} | Table: {Table} | Rows: {Rows} | Success: {Success}",
                payload.Id, payload.OperationType, payload.TableName, payload.AffectedRows, payload.Success);

            await Task.CompletedTask;
            return payload.Id;
        }

        /// <summary>
        /// Get statistics
        /// </summary>
        public async Task<AuditStatistics> GetStatisticsAsync(DateTime? fromDate = null, DateTime? toDate = null)
        {
            var stats = new AuditStatistics
            {
                // In a real implementation, these would come from database queries
                TotalQueries = 0,
                TotalActions = 0,
                Successful = 0,
                Failed = 0,
                AverageProcessingTimeMs = 0,
                OperationsByType = new Dictionary<string, int>(),
                OperationsByTable = new Dictionary<string, int>()
            };

            await Task.CompletedTask;
            return stats;
        }
    }
}
