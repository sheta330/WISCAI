using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// Module 1: The Audit Guard - Background Processor (DECOUPLED V2)
    /// Uses IOutboxService for database-agnostic outbox processing
    /// Can be hosted in any .NET application (Web, Console, Windows Service)
    /// </summary>
    public class OutboxProcessorV2 : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly IOutboxService _outboxService;
        private readonly IAuditService _auditService;
        private readonly ILogger<OutboxProcessorV2> _logger;
        private readonly TimeSpan _processingInterval;
        private readonly TimeSpan _alertingInterval;
        private const int AlertThreshold = 100;
        private DateTime _lastAlertTime = DateTime.MinValue;

        public OutboxProcessorV2(
            IServiceProvider serviceProvider,
            IOutboxService outboxService,
            IAuditService auditService,
            ILogger<OutboxProcessorV2> logger,
            TimeSpan? processingInterval = null)
        {
            _serviceProvider = serviceProvider;
            _outboxService = outboxService;
            _auditService = auditService;
            _logger = logger;
            _processingInterval = processingInterval ?? TimeSpan.FromSeconds(5);
            _alertingInterval = TimeSpan.FromMinutes(1);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "📦 OutboxProcessorV2 (DECOUPLED) started | Interval: {Interval}s | Alert threshold: {Threshold}",
                _processingInterval.TotalSeconds, AlertThreshold);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessBatchAsync(stoppingToken);
                    await CheckAlertThresholdAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ OutboxProcessorV2 error in main loop");
                }

                await Task.Delay(_processingInterval, stoppingToken);
            }

            _logger.LogInformation("📦 OutboxProcessorV2 stopped");
        }

        /// <summary>
        /// Process a batch using decoupled IOutboxService
        /// </summary>
        private async Task ProcessBatchAsync(CancellationToken cancellationToken)
        {
            using var scope = _serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<WiscMindDbContext>();

            // Get raw DbConnection from EF Core context (for decoupled service)
            var connection = dbContext.Database.GetDbConnection();

            try
            {
                if (connection.State != System.Data.ConnectionState.Open)
                    await connection.OpenAsync(cancellationToken);

                // Process batch using decoupled service
                var processedCount = await _outboxService.ProcessOutboxBatchAsync(
                    connection,
                    async entry =>
                    {
                        // Audit handler - processes the outbox entry
                        try
                        {
                            // Deserialize JSON payload if present
                            RowLevelAuditPayload? rowPayload = null;
                            if (!string.IsNullOrEmpty(entry.JsonPayload))
                            {
                                try
                                {
                                    rowPayload = System.Text.Json.JsonSerializer.Deserialize<RowLevelAuditPayload>(
                                        entry.JsonPayload,
                                        new System.Text.Json.JsonSerializerOptions
                                        {
                                            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
                                        });
                                }
                                catch (Exception jsonEx)
                                {
                                    _logger.LogWarning(jsonEx, "⚠️ Failed to deserialize JSON payload for entry {EntryId}", entry.Id);
                                }
                            }

                            Guid auditId;
                            if (!string.IsNullOrEmpty(entry.OperationType) && !string.IsNullOrEmpty(entry.TableName))
                            {
                                auditId = await _auditService.LogActionAsync(
                                    databaseId: entry.DatabaseId,
                                    userRequest: entry.UserRequest,
                                    generatedSql: entry.GeneratedSql,
                                    detectedIntent: entry.DetectedIntent,
                                    operationType: entry.OperationType,
                                    tableName: entry.TableName,
                                    affectedRows: entry.AffectedRows ?? 0,
                                    jsonPayload: rowPayload,
                                    success: entry.Success,
                                    transactionId: entry.TransactionId.ToString(),
                                    errorMessage: entry.ErrorMessage,
                                    processingTimeMs: entry.ProcessingTimeMs);
                            }
                            else
                            {
                                auditId = await _auditService.LogQueryAsync(
                                    databaseId: entry.DatabaseId,
                                    userRequest: entry.UserRequest,
                                    generatedSql: entry.GeneratedSql,
                                    detectedIntent: entry.DetectedIntent,
                                    success: entry.Success,
                                    errorMessage: entry.ErrorMessage,
                                    processingTimeMs: entry.ProcessingTimeMs,
                                    wasRetried: entry.RetryCount > 1,
                                    retryCount: entry.RetryCount - 1);
                            }

                            return auditId != Guid.Empty;
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "❌ Audit handler failed for entry {EntryId}", entry.Id);
                            return false;
                        }
                    },
                    batchSize: 50,
                    cancellationToken: cancellationToken);

                if (processedCount > 0)
                {
                    _logger.LogDebug("✅ Processed {Count} outbox entries", processedCount);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to process outbox batch");
            }
        }

        /// <summary>
        /// Check alerting threshold
        /// </summary>
        private async Task CheckAlertThresholdAsync(CancellationToken cancellationToken)
        {
            if (DateTime.UtcNow - _lastAlertTime < _alertingInterval)
                return;

            using var scope = _serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<WiscMindDbContext>();
            var connection = dbContext.Database.GetDbConnection();

            try
            {
                if (connection.State != System.Data.ConnectionState.Open)
                    await connection.OpenAsync(cancellationToken);

                var stats = await _outboxService.GetStatisticsAsync(connection, cancellationToken);

                if (stats.Pending > AlertThreshold)
                {
                    _lastAlertTime = DateTime.UtcNow;
                    _logger.LogError(
                        "🚨 OUTBOX ALERT: {Count} unprocessed items exceed threshold of {Threshold} | Dead letter: {DeadLetter}",
                        stats.Pending, AlertThreshold, stats.DeadLetter);
                }

                if (stats.DeadLetter > 0)
                {
                    _logger.LogWarning(
                        "⚠️ Outbox has {Count} dead letter entries requiring manual intervention",
                        stats.DeadLetter);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to check alert threshold");
            }
        }
    }
}
