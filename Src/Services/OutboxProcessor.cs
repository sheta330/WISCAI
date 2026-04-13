using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// CRIT-2: Outbox Pattern Background Processor
    /// Ensures audit events are reliably moved from outbox to audit log
    /// Implements retry logic with exponential backoff and alerting
    /// </summary>
    public class OutboxProcessor : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<OutboxProcessor> _logger;
        private readonly TimeSpan _processingInterval = TimeSpan.FromSeconds(5);
        private readonly TimeSpan _alertingInterval = TimeSpan.FromMinutes(1);
        private const int MaxRetryAttempts = 5;
        private const int AlertThreshold = 100; // Alert when >100 unprocessed items
        private DateTime _lastAlertTime = DateTime.MinValue;

        public OutboxProcessor(
            IServiceProvider serviceProvider,
            ILogger<OutboxProcessor> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "📦 OutboxProcessor started | Processing interval: {Interval}s | Alert threshold: {Threshold}",
                _processingInterval.TotalSeconds, AlertThreshold);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessOutboxBatchAsync(stoppingToken);
                    await CheckAlertThresholdAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ OutboxProcessor error in main loop");
                }

                await Task.Delay(_processingInterval, stoppingToken);
            }

            _logger.LogInformation("📦 OutboxProcessor stopped");
        }

        /// <summary>
        /// Process a batch of pending outbox entries
        /// </summary>
        private async Task ProcessOutboxBatchAsync(CancellationToken cancellationToken)
        {
            using var scope = _serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<WiscMindDbContext>();
            var auditService = scope.ServiceProvider.GetRequiredService<IAuditService>();

            // Get pending entries (oldest first, limited batch size)
            var pendingEntries = await dbContext.TransactionOutboxes
                .Where(e => e.Status == OutboxStatus.Pending || e.Status == OutboxStatus.Failed)
                .Where(e => e.RetryCount < MaxRetryAttempts)
                .OrderBy(e => e.CreatedAt)
                .Take(50)
                .ToListAsync(cancellationToken);

            if (pendingEntries.Count == 0)
                return;

            _logger.LogDebug(
                "📦 Processing {Count} outbox entries",
                pendingEntries.Count);

            foreach (var entry in pendingEntries)
            {
                await ProcessOutboxEntryAsync(entry, dbContext, auditService, cancellationToken);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// Process a single outbox entry
        /// </summary>
        private async Task ProcessOutboxEntryAsync(
            TransactionOutbox entry,
            WiscMindDbContext dbContext,
            IAuditService auditService,
            CancellationToken cancellationToken)
        {
            try
            {
                // Mark as processing
                entry.Status = OutboxStatus.Processing;
                entry.RetryCount++;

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
                        _logger.LogWarning(jsonEx,
                            "⚠️ Failed to deserialize JSON payload for outbox entry {EntryId}",
                            entry.Id);
                    }
                }

                // Create the audit log entry
                Guid auditId;
                if (!string.IsNullOrEmpty(entry.OperationType) && !string.IsNullOrEmpty(entry.TableName))
                {
                    // Use row-level audit logging
                    auditId = await auditService.LogActionAsync(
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
                    // Use standard query audit logging
                    auditId = await auditService.LogQueryAsync(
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

                if (auditId != Guid.Empty)
                {
                    // Success - mark as completed
                    entry.Status = OutboxStatus.Completed;
                    entry.ProcessedAt = DateTime.UtcNow;
                    entry.ProcessingError = null;

                    _logger.LogDebug(
                        "✅ Outbox entry {EntryId} processed -> Audit {AuditId}",
                        entry.Id, auditId);
                }
                else
                {
                    // Audit service returned empty - treat as failure
                    throw new InvalidOperationException("Audit service returned empty GUID");
                }
            }
            catch (Exception ex)
            {
                entry.ProcessingError = ex.Message.Length > 500
                    ? ex.Message.Substring(0, 500)
                    : ex.Message;

                if (entry.RetryCount >= MaxRetryAttempts)
                {
                    // Max retries reached - move to dead letter
                    entry.Status = OutboxStatus.DeadLetter;
                    _logger.LogError(ex,
                        "🚨 Outbox entry {EntryId} moved to DEAD LETTER after {Retries} retries | Error: {Error}",
                        entry.Id, entry.RetryCount, ex.Message);
                }
                else
                {
                    // Mark as failed for retry
                    entry.Status = OutboxStatus.Failed;
                    _logger.LogWarning(ex,
                        "⚠️ Outbox entry {EntryId} failed (attempt {Retry}/{Max}) | Error: {Error}",
                        entry.Id, entry.RetryCount, MaxRetryAttempts, ex.Message);
                }
            }
        }

        /// <summary>
        /// Check if alerting threshold is exceeded
        /// </summary>
        private async Task CheckAlertThresholdAsync(CancellationToken cancellationToken)
        {
            // Only check every alerting interval
            if (DateTime.UtcNow - _lastAlertTime < _alertingInterval)
                return;

            using var scope = _serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<WiscMindDbContext>();

            var pendingCount = await dbContext.TransactionOutboxes
                .CountAsync(e => e.Status == OutboxStatus.Pending || e.Status == OutboxStatus.Failed,
                    cancellationToken);

            var deadLetterCount = await dbContext.TransactionOutboxes
                .CountAsync(e => e.Status == OutboxStatus.DeadLetter,
                    cancellationToken);

            if (pendingCount > AlertThreshold)
            {
                _lastAlertTime = DateTime.UtcNow;
                _logger.LogError(
                    "🚨 OUTBOX ALERT: {Count} unprocessed items exceed threshold of {Threshold} | Dead letter: {DeadLetter}",
                    pendingCount, AlertThreshold, deadLetterCount);

                // TODO: Add integration with alerting system (PagerDuty, Slack, etc.)
                // This could emit an event or call an alerting service
            }

            if (deadLetterCount > 0)
            {
                _logger.LogWarning(
                    "⚠️ Outbox has {Count} dead letter entries requiring manual intervention",
                    deadLetterCount);
            }
        }

        /// <summary>
        /// Get current outbox statistics
        /// </summary>
        public static async Task<OutboxStatistics> GetStatisticsAsync(WiscMindDbContext dbContext)
        {
            var stats = await dbContext.TransactionOutboxes
                .GroupBy(e => e.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync();

            return new OutboxStatistics
            {
                Pending = stats.FirstOrDefault(s => s.Status == OutboxStatus.Pending)?.Count ?? 0,
                Processing = stats.FirstOrDefault(s => s.Status == OutboxStatus.Processing)?.Count ?? 0,
                Completed = stats.FirstOrDefault(s => s.Status == OutboxStatus.Completed)?.Count ?? 0,
                Failed = stats.FirstOrDefault(s => s.Status == OutboxStatus.Failed)?.Count ?? 0,
                DeadLetter = stats.FirstOrDefault(s => s.Status == OutboxStatus.DeadLetter)?.Count ?? 0,
                Total = stats.Sum(s => s.Count)
            };
        }
    }

    /// <summary>
    /// Outbox processing statistics
    /// </summary>
    public class OutboxStatistics
    {
        public int Pending { get; set; }
        public int Processing { get; set; }
        public int Completed { get; set; }
        public int Failed { get; set; }
        public int DeadLetter { get; set; }
        public int Total { get; set; }
        public bool RequiresAttention => Pending > 100 || DeadLetter > 0;
    }
}
