using Microsoft.AspNetCore.Mvc;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Services;

namespace Wisc.Mind.API.Controllers
{
    /// <summary>
    /// Temporary controller for manual metadata enrichment
    /// Allows triggering AI-powered description generation on-demand
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class MetadataEnrichmentController : ControllerBase
    {
        private readonly IAdaptiveMetadataEnricher _enricher;
        private readonly IMetadataSyncService _metadataSync;
        private readonly ILogger<MetadataEnrichmentController> _logger;

        public MetadataEnrichmentController(
            IAdaptiveMetadataEnricher enricher,
            IMetadataSyncService metadataSync,
            ILogger<MetadataEnrichmentController> logger)
        {
            _enricher = enricher;
            _metadataSync = metadataSync;
            _logger = logger;
        }

        /// <summary>
        /// 🧠 Trigger manual enrichment for a specific database
        /// This will generate AI-powered descriptions for all tables/columns with empty descriptions
        /// </summary>
        /// <param name="databaseId">The database ID to enrich</param>
        /// <param name="forceReEnrich">If true, also re-enrich AI-generated descriptions</param>
        /// <returns>Enrichment statistics and results</returns>
        [HttpPost("enrich/{databaseId:guid}")]
        public async Task<IActionResult> EnrichDatabase(
            Guid databaseId,
            [FromQuery] bool forceReEnrich = false)
        {
            _logger.LogInformation(
                "🧠 Manual enrichment triggered | Database: {DatabaseId} | ForceReEnrich: {Force}",
                databaseId, forceReEnrich);

            try
            {
                // Check if database exists
                var database = await _metadataSync.GetDatabaseAsync(databaseId);
                if (database == null)
                {
                    return NotFound(new { error = $"Database {databaseId} not found" });
                }

                // Get current status before enrichment
                var statusBefore = await _enricher.GetEnrichmentStatusAsync(databaseId);

                // Run enrichment
                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                var stats = await _enricher.EnrichDatabaseAsync(databaseId, forceReEnrich);
                stopwatch.Stop();

                // Get status after enrichment
                var statusAfter = await _enricher.GetEnrichmentStatusAsync(databaseId);

                var result = new
                {
                    success = true,
                    databaseId,
                    databaseName = database.DbName,
                    duration = $"{stopwatch.Elapsed.TotalSeconds:F1}s",
                    statistics = stats,
                    status = new
                    {
                        before = statusBefore,
                        after = statusAfter
                    },
                    insights = stats.Insights,
                    message = $"✅ Enrichment completed! Tables enriched: {stats.TablesEnriched}, Columns enriched: {stats.ColumnsEnriched}"
                };

                _logger.LogInformation(
                    "✅ Manual enrichment completed | Database: {DatabaseId} | Tables: {Tables} | Columns: {Columns} | Time: {Time:F1}s",
                    databaseId, stats.TablesEnriched, stats.ColumnsEnriched, stopwatch.Elapsed.TotalSeconds);

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Manual enrichment failed for database {DatabaseId}", databaseId);
                return StatusCode(500, new
                {
                    success = false,
                    error = ex.Message,
                    databaseId
                });
            }
        }

        /// <summary>
        /// 🔄 Run self-correction on existing AI-generated descriptions
        /// This will re-evaluate and improve descriptions based on new relationship insights
        /// </summary>
        [HttpPost("self-correct/{databaseId:guid}")]
        public async Task<IActionResult> SelfCorrect(Guid databaseId)
        {
            _logger.LogInformation("🔄 Manual self-correction triggered | Database: {DatabaseId}", databaseId);

            try
            {
                var database = await _metadataSync.GetDatabaseAsync(databaseId);
                if (database == null)
                {
                    return NotFound(new { error = $"Database {databaseId} not found" });
                }

                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                var stats = await _enricher.SelfCorrectAsync(databaseId);
                stopwatch.Stop();

                var result = new
                {
                    success = true,
                    databaseId,
                    databaseName = database.DbName,
                    duration = $"{stopwatch.Elapsed.TotalSeconds:F1}s",
                    statistics = stats,
                    insights = stats.Insights,
                    message = $"🔄 Self-correction completed! Tables improved: {stats.TablesEnriched}"
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Self-correction failed for database {DatabaseId}", databaseId);
                return StatusCode(500, new
                {
                    success = false,
                    error = ex.Message,
                    databaseId
                });
            }
        }

        /// <summary>
        /// 📊 Get enrichment status for a database
        /// Shows which tables have been enriched, user-defined descriptions, etc.
        /// </summary>
        [HttpGet("status/{databaseId:guid}")]
        public async Task<IActionResult> GetEnrichmentStatus(Guid databaseId)
        {
            try
            {
                var database = await _metadataSync.GetDatabaseAsync(databaseId);
                if (database == null)
                {
                    return NotFound(new { error = $"Database {databaseId} not found" });
                }

                var status = await _enricher.GetEnrichmentStatusAsync(databaseId);

                // Get detailed table status
                var tables = await _metadataSync.GetDatabaseTablesAsync(databaseId);
                var tableDetails = tables.Select(t => new
                {
                    t.TableName,
                    t.TableDescription,
                    t.DescriptionSource,
                    isEnriched = t.DescriptionSource == DescriptionSource.AIGenerated ||
                                t.DescriptionSource == DescriptionSource.AIEnhanced,
                    isUserDefined = t.DescriptionSource == DescriptionSource.UserDefined
                }).ToList();

                var result = new
                {
                    databaseId,
                    databaseName = database.DbName,
                    status,
                    summary = new
                    {
                        totalTables = tables.Count,
                        enrichedTables = tableDetails.Count(t => t.isEnriched),
                        userDefinedTables = tableDetails.Count(t => t.isUserDefined),
                        emptyDescriptions = tableDetails.Count(t => string.IsNullOrEmpty(t.TableDescription))
                    },
                    tables = tableDetails
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get enrichment status for database {DatabaseId}", databaseId);
                return StatusCode(500, new { error = ex.Message });
            }
        }

        /// <summary>
        /// 🔥 Quick enrich - Enrich a specific table by name (useful for testing)
        /// </summary>
        [HttpPost("quick-enrich/{databaseId:guid}")]
        public async Task<IActionResult> QuickEnrich(
            Guid databaseId,
            [FromBody] QuickEnrichRequest request)
        {
            try
            {
                var database = await _metadataSync.GetDatabaseAsync(databaseId);
                if (database == null)
                {
                    return NotFound(new { error = $"Database {databaseId} not found" });
                }

                // Queue for background enrichment
                MetadataEnrichmentBackgroundService.QueueForEnrichment(
                    databaseId,
                    EnrichmentType.ForceReEnrich,
                    triggerSource: $"ManualQuickEnrich-{request.TableName ?? "All"}");

                return Ok(new
                {
                    success = true,
                    message = $"🔥 Quick enrich queued for database {database.DbName} (Table: {request.TableName ?? "All"})",
                    databaseId,
                    tableName = request.TableName
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        }
    }

    public class QuickEnrichRequest
    {
        public string? TableName { get; set; }
    }
}
