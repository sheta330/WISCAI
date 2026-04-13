using System.Collections.Concurrent;
using Wisc.Mind.Domain.Entities;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// Background service that triggers metadata enrichment after database sync
    /// Implements self-correction scheduling and enrichment queue management
    /// </summary>
    public class MetadataEnrichmentBackgroundService : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<MetadataEnrichmentBackgroundService> _logger;

        // Queue for databases pending enrichment
        private static readonly ConcurrentQueue<EnrichmentRequest> _enrichmentQueue = new();
        private static readonly ConcurrentDictionary<Guid, DateTime> _lastEnrichmentTime = new();

        // Configuration
        private readonly TimeSpan _selfCorrectionInterval = TimeSpan.FromHours(24); // Run self-correction daily
        private readonly TimeSpan _queueProcessingInterval = TimeSpan.FromSeconds(30);
        private readonly TimeSpan _minTimeBetweenEnrichments = TimeSpan.FromMinutes(5);

        public MetadataEnrichmentBackgroundService(
            IServiceProvider serviceProvider,
            ILogger<MetadataEnrichmentBackgroundService> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "🚀 Metadata Enrichment Background Service started | Queue Check: {QueueInterval} | Self-Correction: {CorrectionInterval}",
                _queueProcessingInterval, _selfCorrectionInterval);

            // Start queue processing
            var queueTask = ProcessEnrichmentQueueAsync(stoppingToken);

            // Start periodic self-correction
            var selfCorrectionTask = RunSelfCorrectionAsync(stoppingToken);

            await Task.WhenAll(queueTask, selfCorrectionTask);
        }

        /// <summary>
        /// Continuously processes the enrichment queue
        /// </summary>
        private async Task ProcessEnrichmentQueueAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    while (_enrichmentQueue.TryDequeue(out var request))
                    {
                        // Rate limiting: Don't enrich the same database too frequently
                        if (_lastEnrichmentTime.TryGetValue(request.DatabaseId, out var lastTime))
                        {
                            var timeSinceLast = DateTime.UtcNow - lastTime;
                            if (timeSinceLast < _minTimeBetweenEnrichments)
                            {
                                _logger.LogInformation(
                                    "⏳ Skipping enrichment for {DatabaseId} - enriched {Minutes:F1} minutes ago (min: {MinMinutes}m)",
                                    request.DatabaseId, timeSinceLast.TotalMinutes, _minTimeBetweenEnrichments.TotalMinutes);
                                continue;
                            }
                        }

                        await EnrichDatabaseAsync(request);
                        _lastEnrichmentTime[request.DatabaseId] = DateTime.UtcNow;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ Error processing enrichment queue");
                }

                await Task.Delay(_queueProcessingInterval, stoppingToken);
            }
        }

        /// <summary>
        /// Periodically runs self-correction on all enriched databases
        /// </summary>
        private async Task RunSelfCorrectionAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(_selfCorrectionInterval, stoppingToken);

                    if (stoppingToken.IsCancellationRequested)
                        break;

                    _logger.LogInformation("🔄 Starting periodic self-correction cycle...");

                    using var scope = _serviceProvider.CreateScope();
                    var enricher = scope.ServiceProvider.GetRequiredService<IAdaptiveMetadataEnricher>();
                    var metadataSync = scope.ServiceProvider.GetRequiredService<IMetadataSyncService>();

                    // Get all databases
                    var databases = await metadataSync.GetAllDatabasesAsync();

                    foreach (var db in databases)
                    {
                        try
                        {
                            var status = await enricher.GetEnrichmentStatusAsync(db.Id);

                            // Only run self-correction if database has AI-generated descriptions
                            if (status.EnrichedTables > 0 && !status.IsEnrichmentInProgress)
                            {
                                _logger.LogInformation(
                                    "🔍 Running self-correction for {DbName} ({DatabaseId}) | Enriched Tables: {EnrichedCount}",
                                    db.DbName, db.Id, status.EnrichedTables);

                                var stats = await enricher.SelfCorrectAsync(db.Id);

                                _logger.LogInformation(
                                    "✅ Self-correction completed for {DbName} | Improved: {Improved} | Insights: {InsightCount}",
                                    db.DbName, stats.TablesEnriched, stats.Insights.Count);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "❌ Self-correction failed for database {DatabaseId}", db.Id);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ Error in self-correction cycle");
                }
            }
        }

        /// <summary>
        /// Performs enrichment for a single database
        /// </summary>
        private async Task EnrichDatabaseAsync(EnrichmentRequest request)
        {
            _logger.LogInformation(
                "🧠 Starting background enrichment | Database: {DatabaseId} | Type: {Type} | Trigger: {Trigger}",
                request.DatabaseId, request.Type, request.TriggerSource);

            try
            {
                using var scope = _serviceProvider.CreateScope();
                var enricher = scope.ServiceProvider.GetRequiredService<IAdaptiveMetadataEnricher>();

                EnrichmentStatistics stats;

                switch (request.Type)
                {
                    case EnrichmentType.Initial:
                        stats = await enricher.EnrichDatabaseAsync(request.DatabaseId, forceReEnrich: false);
                        break;
                    case EnrichmentType.ForceReEnrich:
                        stats = await enricher.EnrichDatabaseAsync(request.DatabaseId, forceReEnrich: true);
                        break;
                    case EnrichmentType.SelfCorrection:
                        stats = await enricher.SelfCorrectAsync(request.DatabaseId);
                        break;
                    default:
                        stats = await enricher.EnrichDatabaseAsync(request.DatabaseId);
                        break;
                }

                _logger.LogInformation(
                    "✅ Background enrichment completed | Database: {DatabaseId} | Tables: {TablesEnriched} | Columns: {ColsEnriched} | Duration: {Duration:F1}s",
                    request.DatabaseId, stats.TablesEnriched, stats.ColumnsEnriched, stats.Duration.TotalSeconds);

                if (stats.Insights.Any())
                {
                    foreach (var insight in stats.Insights.Take(5))
                    {
                        _logger.LogInformation("💡 Insight: {Insight}", insight);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Background enrichment failed for database {DatabaseId}", request.DatabaseId);
            }
        }

        /// <summary>
        /// Public API: Queue a database for enrichment
        /// Call this after metadata sync or when database profile is updated
        /// </summary>
        public static void QueueForEnrichment(
            Guid databaseId,
            EnrichmentType type = EnrichmentType.Initial,
            string triggerSource = "Unknown")
        {
            var request = new EnrichmentRequest
            {
                DatabaseId = databaseId,
                Type = type,
                TriggerSource = triggerSource,
                RequestedAt = DateTime.UtcNow
            };

            _enrichmentQueue.Enqueue(request);
        }

        /// <summary>
        /// Get current queue status
        /// </summary>
        public static (int QueueLength, int PendingDatabases) GetQueueStatus()
        {
            return (_enrichmentQueue.Count, _lastEnrichmentTime.Count);
        }

    }

    /// <summary>
    /// Type of enrichment to perform
    /// </summary>
    public enum EnrichmentType
    {
        Initial = 0,        // First-time enrichment
        ForceReEnrich = 1,  // Force re-enrichment of AI-generated descriptions
        SelfCorrection = 2  // Self-correction cycle
    }

    /// <summary>
    /// Request for database enrichment
    /// </summary>
    public class EnrichmentRequest
    {
        public Guid DatabaseId { get; set; }
        public EnrichmentType Type { get; set; }
        public string TriggerSource { get; set; } = string.Empty;
        public DateTime RequestedAt { get; set; }
    }
}
