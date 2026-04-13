using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.DynamicAgents.LLM;
using Wisc.Mind.Infrastructure.Data;
using System.Collections.Concurrent;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// Adaptive Metadata Enricher with Self-Correction
    /// Intelligently generates and refines table/column descriptions using AI
    /// </summary>
    public class AdaptiveMetadataEnricher : IAdaptiveMetadataEnricher
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly ILLMClient _llmClient;
        private readonly GeminiLLMClient _geminiClient;
        private readonly ILogger<AdaptiveMetadataEnricher> _logger;

        // Batching configuration
        private const int BatchSize = 10;
        private const int GeminiMaxOutputTokens = 8000;
        private const int BatchDelayMs = 10000; // 10 seconds between batches for rate limit
        private const int MaxRetries = 3; // Max retries for 429 errors
        private static readonly Regex RetryAfterRegex = new Regex(
            @"retry[_-]?after[""']?\s*[:=]\s*(\d+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Concurrent enrichment tracking
        private static readonly HashSet<Guid> _enrichmentInProgress = new();
        private static readonly object _lockObj = new();

        public AdaptiveMetadataEnricher(
            WiscMindDbContext dbContext,
            ILLMClient llmClient,
            GeminiLLMClient geminiClient,
            ILogger<AdaptiveMetadataEnricher> logger)
        {
            _dbContext = dbContext;
            _llmClient = llmClient;
            _geminiClient = geminiClient;
            _logger = logger;
        }

        /// <summary>
        /// Main enrichment orchestrator - runs after metadata sync
        /// </summary>
        public async Task<EnrichmentStatistics> EnrichDatabaseAsync(Guid databaseId, bool forceReEnrich = false)
        {
            lock (_lockObj)
            {
                if (_enrichmentInProgress.Contains(databaseId))
                {
                    _logger.LogWarning("🚫 Enrichment already in progress for database {DatabaseId}", databaseId);
                    return new EnrichmentStatistics();
                }
                _enrichmentInProgress.Add(databaseId);
            }

            var stopwatch = Stopwatch.StartNew();
            var stats = new EnrichmentStatistics();

            try
            {
                _logger.LogInformation(
                    "🧠 Starting Adaptive Metadata Enrichment | Database: {DatabaseId} | ForceReEnrich: {Force}",
                    databaseId, forceReEnrich);

                // 🔥 Console visibility for Oracle processing
                Console.WriteLine($"🔥🔥🔥 ENRICHMENT STARTED FOR DATABASE {databaseId} 🔥🔥🔥");

                // 1. Load full database context
                var database = await _dbContext.DatabasesRegistry
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == databaseId);

                if (database == null)
                {
                    _logger.LogError("Database {DatabaseId} not found", databaseId);
                    return stats;
                }

                // 2. Load all tables with columns and relationships
                var allTables = await _dbContext.DatabaseTables
                    .AsNoTracking()
                    .Where(t => t.DatabaseId == databaseId)
                    .Include(t => t.Columns)
                    .ToListAsync();

                var allRelationships = await _dbContext.TableRelationships
                    .AsNoTracking()
                    .Where(r => allTables.Select(t => t.Id).Contains(r.SourceTableId) ||
                               allTables.Select(t => t.Id).Contains(r.TargetTableId))
                    .ToListAsync();

                _logger.LogInformation(
                    "📊 Context loaded | Tables: {TableCount} | Columns: {ColumnCount} | Relationships: {RelCount}",
                    allTables.Count,
                    allTables.Sum(t => t.Columns?.Count ?? 0),
                    allRelationships.Count);

                // 🔥 NEW: Gemini Batch Processing - Process 10 tables at once with global context
                var tablesToEnrich = allTables
                    .Where(t => ShouldEnrich(t.TableDescription, t.DescriptionSource) || forceReEnrich)
                    .ToList();

                stats.TablesSkipped = allTables.Count - tablesToEnrich.Count;

                _logger.LogInformation(
                    "🚀 Starting Gemini Batch Enrichment | Tables to process: {Count} | Batch size: {BatchSize}",
                    tablesToEnrich.Count, BatchSize);

                // Process in batches of 10
                var batches = tablesToEnrich.Chunk(BatchSize).ToList();
                for (int i = 0; i < batches.Count; i++)
                {
                    var batch = batches[i];
                    _logger.LogInformation(
                        "📦 Processing batch {Current}/{Total} ({Tables} tables)...",
                        i + 1, batches.Count, batch.Count());

                    var batchResults = await EnrichBatchAsync(
                        batch.ToList(),
                        allTables,           // Full schema context (170 table names)
                        allRelationships,
                        database.DbDescription);

                    // Save batch results
                    foreach (var result in batchResults)
                    {
                        if (result.Value.ConfidenceScore > 0.7)
                        {
                            await SaveTableEnrichment(result.Key, result.Value, forceReEnrich);
                            stats.TablesEnriched++;
                            stats.Insights.Add($"✅ Table '{result.Value.TableName}': {result.Value.EnglishDescription}");
                            _logger.LogInformation(
                                "✨ Enriched: {Table} | Confidence: {Confidence:F2}",
                                result.Value.TableName, result.Value.ConfidenceScore);
                        }
                        else
                        {
                            stats.TablesSkipped++;
                            _logger.LogWarning("⚠️ Low confidence for table {Table}", result.Value.TableName);
                        }
                    }

                    // 🛡️ Rate Limit Protection: 10 second delay between batches for Gemini Free Tier
                    if (i < batches.Count - 1)
                    {
                        _logger.LogInformation(
                            "⏳ Rate limit protection: Waiting {Delay}s before next batch... ({Completed}/{Total} completed)",
                            BatchDelayMs / 1000, i + 1, batches.Count);
                        await Task.Delay(BatchDelayMs);
                    }
                }

                // 4. Enrich columns with table context
                foreach (var table in allTables.Where(t => t.Columns?.Any() == true))
                {
                    var tableColumns = table.Columns!.ToList();
                    foreach (var column in tableColumns)
                    {
                        if (!ShouldEnrich(column.ColumnDescription, column.DescriptionSource) && !forceReEnrich)
                        {
                            stats.ColumnsSkipped++;
                            continue;
                        }

                        var result = await EnrichColumnAsync(column, table, tableColumns, database.DbDescription);

                        if (result != null && result.ConfidenceScore > 0.7)
                        {
                            await SaveColumnEnrichment(column.Id, result, forceReEnrich);
                            stats.ColumnsEnriched++;
                        }
                        else
                        {
                            stats.ColumnsSkipped++;
                        }
                    }
                }

                stopwatch.Stop();
                stats.Duration = stopwatch.Elapsed;
                stats.RelationshipsAnalyzed = allRelationships.Count;

                _logger.LogInformation(
                    "🎉 Enrichment completed | Tables: {TablesEnriched}/{TablesTotal} | Columns: {ColsEnriched}/{ColsTotal} | Duration: {Duration:F1}s",
                    stats.TablesEnriched, allTables.Count,
                    stats.ColumnsEnriched, allTables.Sum(t => t.Columns?.Count ?? 0),
                    stats.Duration.TotalSeconds);

                return stats;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Enrichment failed for database {DatabaseId}", databaseId);
                throw;
            }
            finally
            {
                lock (_lockObj)
                {
                    _enrichmentInProgress.Remove(databaseId);
                }
            }
        }

        /// <summary>
        /// Self-Correction: Re-evaluates and improves existing AI-generated descriptions
        /// based on new insights from relationship analysis and query patterns
        /// </summary>
        public async Task<EnrichmentStatistics> SelfCorrectAsync(Guid databaseId)
        {
            var stopwatch = Stopwatch.StartNew();
            var stats = new EnrichmentStatistics();

            _logger.LogInformation("🔄 Starting Self-Correction | Database: {DatabaseId}", databaseId);

            // 1. Load context
            var allTables = await _dbContext.DatabaseTables
                .Where(t => t.DatabaseId == databaseId)
                .Include(t => t.Columns)
                .ToListAsync();

            var aiGeneratedTables = allTables
                .Where(t => t.DescriptionSource == DescriptionSource.AIGenerated ||
                           t.DescriptionSource == DescriptionSource.AIEnhanced)
                .ToList();

            if (!aiGeneratedTables.Any())
            {
                _logger.LogInformation("ℹ️ No AI-generated descriptions to self-correct");
                return stats;
            }

            _logger.LogInformation("🔍 Found {Count} AI-generated descriptions to evaluate", aiGeneratedTables.Count);

            // 2. Deep relationship analysis for insights
            var relationships = await _dbContext.TableRelationships
                .Where(r => allTables.Select(t => t.Id).Contains(r.SourceTableId))
                .ToListAsync();

            var insights = AnalyzeRelationshipsForInsights(allTables, relationships);
            stats.Insights.AddRange(insights);

            // 3. Re-enrich tables with new insights
            foreach (var table in aiGeneratedTables)
            {
                var relatedTables = GetRelatedTables(table, allTables, relationships);
                var relationshipContext = BuildRelationshipContext(table, relatedTables, relationships);

                // Check if current description needs improvement
                var needsImprovement = await EvaluateDescriptionQualityAsync(
                    table.TableDescription,
                    table.TableName,
                    relationshipContext);

                if (needsImprovement)
                {
                    _logger.LogInformation("📝 Description for '{Table}' needs improvement. Re-enriching...", table.TableName);

                    var result = await EnrichTableAsync(
                        databaseId, table, allTables, relationships,
                        $"Self-correction mode. Insights: {string.Join("; ", insights.Take(3))}");

                    if (result != null && result.ConfidenceScore > 0.75)
                    {
                        await SaveTableEnrichment(table.Id, result, forceReEnrich: true);
                        stats.TablesEnriched++;
                        stats.Insights.Add($"🔄 Self-corrected '{table.TableName}': {result.EnglishDescription}");
                    }
                }
                else
                {
                    stats.TablesSkipped++;
                }
            }

            stopwatch.Stop();
            stats.Duration = stopwatch.Elapsed;

            _logger.LogInformation(
                "✅ Self-correction completed | Improved: {Improved} | Skipped: {Skipped} | Insights: {InsightCount}",
                stats.TablesEnriched, stats.TablesSkipped, stats.Insights.Count);

            return stats;
        }

        /// <summary>
        /// Generates bilingual descriptions for a table with full contextual awareness
        /// </summary>
        public async Task<EnrichmentResult?> EnrichTableAsync(
            Guid databaseId,
            DatabaseTable table,
            List<DatabaseTable> allTables,
            List<TableRelationship> relationships,
            string? databaseDescription)
        {
            try
            {
                // Build comprehensive context
                var relatedTables = GetRelatedTables(table, allTables, relationships);
                var relationshipSummary = BuildRelationshipSummary(table, relatedTables, relationships);
                var columnSummary = string.Join(", ", table.Columns?.Select(c => c.ColumnName).Take(5) ?? Array.Empty<string>());

                var prompt = $@"You are an expert database analyst. Generate business-friendly descriptions for a database table.

DATABASE CONTEXT:
- Database Description: {databaseDescription ?? "Not provided"}
- Total Tables in Database: {allTables.Count}

TABLE TO DESCRIBE:
- Table Name: {table.TableName}
- Columns: {columnSummary}

RELATIONSHIP CONTEXT:
{relationshipSummary}

TASK: Generate bilingual descriptions (English and Arabic) that explain:
1. What business entity this table represents
2. What data it stores
3. How it relates to other tables (if applicable)

RULES:
- English description should be clear, business-friendly (not technical)
- Arabic description should be professional and natural
- If table name is encoded (e.g., HIST_CONN_REGISTER), infer meaning from patterns and relationships
- Consider the broader database context
- Confidence score should reflect how well you understand this table

RESPOND WITH STRICT JSON ONLY:
{{
  ""englishDescription"": ""Clear business description in English"",
  ""arabicDescription"": ""وصف احترافي بالعربية"",
  ""reasoning"": ""Brief explanation of how you inferred the meaning"",
  ""confidenceScore"": 0.85
}}";

                var response = await _llmClient.SendAsync(new LLMChatRequest
                {
                    SystemPrompt = "You are a database schema analyst specializing in business semantics. Provide accurate, bilingual descriptions.",
                    UserPrompt = prompt,
                    Temperature = 0.3,
                    MaxTokens = 1500
                });

                if (string.IsNullOrWhiteSpace(response.Content))
                {
                    _logger.LogWarning("LLM returned empty response for table {Table}", table.TableName);
                    return null;
                }

                // Parse JSON response
                var result = ParseEnrichmentResponse(response.Content);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to enrich table {Table}", table.TableName);
                return null;
            }
        }

        /// <summary>
        /// Generates descriptions for a column with table context
        /// </summary>
        public async Task<EnrichmentResult?> EnrichColumnAsync(
            TableColumn column,
            DatabaseTable table,
            List<TableColumn> allColumnsInTable,
            string? databaseDescription)
        {
            try
            {
                var keyIndicators = new List<string>();
                if (column.IsPrimaryKey) keyIndicators.Add("Primary Key");
                if (column.IsForeignKey) keyIndicators.Add("Foreign Key");
                if (column.IsSensitive) keyIndicators.Add("Sensitive Data");

                var prompt = $@"Describe this database column in business terms.

DATABASE CONTEXT: {databaseDescription ?? "Not provided"}

TABLE: {table.TableName} - {table.TableDescription ?? "No description"}

COLUMN TO DESCRIBE:
- Name: {column.ColumnName}
- Data Type: {column.DataType}
- Key Properties: {string.Join(", ", keyIndicators)}
- Other columns in table: {string.Join(", ", allColumnsInTable.Where(c => c.Id != column.Id).Select(c => c.ColumnName).Take(5))}

RULES:
- English: Business meaning, not technical
- Arabic: Natural, professional Arabic
- Infer business purpose from name patterns (e.g., 'CreatedAt' = timestamp, 'Amount' = monetary value)
- High confidence for obvious patterns, lower for ambiguous names

RESPOND WITH STRICT JSON:
{{
  ""englishDescription"": ""Business description in English"",
  ""arabicDescription"": ""الوصف بالعربية"",
  ""reasoning"": ""How you inferred the meaning"",
  ""confidenceScore"": 0.90
}}";

                var response = await _llmClient.SendAsync(new LLMChatRequest
                {
                    SystemPrompt = "Database column analyzer. Provide clear business descriptions.",
                    UserPrompt = prompt,
                    Temperature = 0.2,
                    MaxTokens = 800
                });

                if (string.IsNullOrWhiteSpace(response.Content))
                    return null;

                return ParseEnrichmentResponse(response.Content);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to enrich column {Column} in table {Table}", column.ColumnName, table.TableName);
                return null;
            }
        }

        /// <summary>
        /// Determines if a description should be enriched based on its source
        /// </summary>
        public bool ShouldEnrich(string? currentDescription, DescriptionSource source)
        {
            // Never overwrite user-defined descriptions
            if (source == DescriptionSource.UserDefined)
                return false;

            // Enrich if empty or default
            if (string.IsNullOrWhiteSpace(currentDescription) ||
                currentDescription.StartsWith("Table ", StringComparison.OrdinalIgnoreCase) ||
                currentDescription.Equals(currentDescription.Trim(), StringComparison.OrdinalIgnoreCase) == false)
                return true;

            // Enrich if AI-generated (allows self-correction)
            if (source == DescriptionSource.AIGenerated || source == DescriptionSource.AIEnhanced)
                return true;

            // Enrich if unknown source and description looks auto-generated
            if (source == DescriptionSource.Unknown || source == DescriptionSource.ImportedFromDb)
            {
                // Check if it's a generic/system description
                var genericPatterns = new[] { "table", "column", "field", "data", "info" };
                if (genericPatterns.Any(p => currentDescription.Contains(p, StringComparison.OrdinalIgnoreCase)) &&
                    currentDescription.Length < 30)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Gets current enrichment status for a database
        /// </summary>
        public async Task<EnrichmentStatus> GetEnrichmentStatusAsync(Guid databaseId)
        {
            var tables = await _dbContext.DatabaseTables
                .AsNoTracking()
                .Where(t => t.DatabaseId == databaseId)
                .ToListAsync();

            var isInProgress = false;
            lock (_lockObj)
            {
                isInProgress = _enrichmentInProgress.Contains(databaseId);
            }

            return new EnrichmentStatus
            {
                DatabaseId = databaseId,
                LastEnrichedAt = tables.Max(t => t.UpdatedAt),
                TotalTables = tables.Count,
                EnrichedTables = tables.Count(t => t.DescriptionSource == DescriptionSource.AIGenerated ||
                                                  t.DescriptionSource == DescriptionSource.AIEnhanced),
                UserDefinedDescriptions = tables.Count(t => t.DescriptionSource == DescriptionSource.UserDefined),
                IsEnrichmentInProgress = isInProgress
            };
        }

        #region Private Helpers

        private List<DatabaseTable> GetRelatedTables(
            DatabaseTable table,
            List<DatabaseTable> allTables,
            List<TableRelationship> relationships)
        {
            var relatedIds = relationships
                .Where(r => r.SourceTableId == table.Id || r.TargetTableId == table.Id)
                .Select(r => r.SourceTableId == table.Id ? r.TargetTableId : r.SourceTableId)
                .Distinct()
                .ToList();

            return allTables.Where(t => relatedIds.Contains(t.Id)).ToList();
        }

        private string BuildRelationshipSummary(
            DatabaseTable table,
            List<DatabaseTable> relatedTables,
            List<TableRelationship> relationships)
        {
            if (!relatedTables.Any())
                return "- No known relationships";

            var lines = new List<string>();
            foreach (var related in relatedTables.Take(3))
            {
                var rel = relationships.FirstOrDefault(r =>
                    (r.SourceTableId == table.Id && r.TargetTableId == related.Id) ||
                    (r.TargetTableId == table.Id && r.SourceTableId == related.Id));

                if (rel != null)
                {
                    lines.Add($"- Related to '{related.TableName}': {rel.JoinCondition}");
                }
            }
            return string.Join("\n", lines);
        }

        private string BuildRelationshipContext(DatabaseTable table, List<DatabaseTable> relatedTables, List<TableRelationship> relationships)
        {
            if (!relatedTables.Any())
                return "No relationships";

            return $"Table '{table.TableName}' is related to: {string.Join(", ", relatedTables.Select(t => t.TableName))}";
        }

        private List<string> AnalyzeRelationshipsForInsights(List<DatabaseTable> tables, List<TableRelationship> relationships)
        {
            var insights = new List<string>();

            // Detect hub tables (highly connected)
            var hubTables = relationships
                .GroupBy(r => r.SourceTableId)
                .Select(g => new { TableId = g.Key, Count = g.Count() })
                .Where(x => x.Count > 3)
                .ToList();

            foreach (var hub in hubTables)
            {
                var table = tables.FirstOrDefault(t => t.Id == hub.TableId);
                if (table != null)
                {
                    insights.Add($"'{table.TableName}' appears to be a central hub table with {hub.Count} relationships");
                }
            }

            // Detect isolated tables
            var connectedTableIds = relationships.Select(r => r.SourceTableId)
                .Union(relationships.Select(r => r.TargetTableId))
                .Distinct();

            var isolatedTables = tables.Where(t => !connectedTableIds.Contains(t.Id)).ToList();
            if (isolatedTables.Any())
            {
                insights.Add($"Found {isolatedTables.Count} isolated tables: {string.Join(", ", isolatedTables.Take(3).Select(t => t.TableName))}");
            }

            return insights;
        }

        private async Task<bool> EvaluateDescriptionQualityAsync(
            string? currentDescription,
            string tableName,
            string relationshipContext)
        {
            if (string.IsNullOrWhiteSpace(currentDescription))
                return true;

            // Simple heuristics for quality check
            var hasBusinessTerms = new[] { "customer", "order", "product", "user", "account", "transaction", "payment", "inventory" }
                .Any(term => currentDescription.Contains(term, StringComparison.OrdinalIgnoreCase));

            var isShort = currentDescription.Length < 30;
            var isGeneric = currentDescription.Contains("table", StringComparison.OrdinalIgnoreCase) &&
                           !currentDescription.Contains("for", StringComparison.OrdinalIgnoreCase);

            // Re-enrich if description is short, generic, or lacks business terms
            return isShort || isGeneric || !hasBusinessTerms;
        }

        private EnrichmentResult? ParseEnrichmentResponse(string json)
        {
            try
            {
                // Clean up potential markdown
                json = json.Replace("```json", "").Replace("```", "").Trim();

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var result = new EnrichmentResult
                {
                    EnglishDescription = GetJsonString(root, "englishDescription") ??
                                        GetJsonString(root, "EnglishDescription") ??
                                        "No description generated",
                    ArabicDescription = GetJsonString(root, "arabicDescription") ??
                                       GetJsonString(root, "ArabicDescription") ??
                                       "لا يوجد وصف",
                    Reasoning = GetJsonString(root, "reasoning") ??
                               GetJsonString(root, "Reasoning") ??
                               "",
                    ConfidenceScore = GetJsonDouble(root, "confidenceScore")
                };

                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to parse enrichment response: {Json}", json.Substring(0, Math.Min(200, json.Length)));
                return null;
            }
        }

        private string? GetJsonString(JsonElement element, string propertyName)
        {
            if (element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString();
            return null;
        }

        private double GetJsonDouble(JsonElement element, string propertyName)
        {
            if (element.TryGetProperty(propertyName, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.Number)
                    return prop.GetDouble();
                if (prop.ValueKind == JsonValueKind.String && double.TryParse(prop.GetString(), out var val))
                    return val;
            }
            return 0.5; // Default confidence
        }

        private async Task SaveTableEnrichment(Guid tableId, EnrichmentResult result, bool forceReEnrich)
        {
            var table = await _dbContext.DatabaseTables.FindAsync(tableId);
            if (table == null) return;

            // Build bilingual description
            var bilingualDesc = $"{result.EnglishDescription} | {result.ArabicDescription}";

            table.TableDescription = bilingualDesc;
            table.DescriptionSource = forceReEnrich && table.DescriptionSource == DescriptionSource.AIGenerated
                ? DescriptionSource.AIGenerated  // Keep as AI-generated if re-enriching
                : (table.DescriptionSource == DescriptionSource.UserDefined
                    ? DescriptionSource.AIEnhanced  // User + AI
                    : DescriptionSource.AIGenerated); // Pure AI
            table.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();
        }

        private async Task SaveColumnEnrichment(Guid columnId, EnrichmentResult result, bool forceReEnrich)
        {
            var column = await _dbContext.TableColumns.FindAsync(columnId);
            if (column == null) return;

            var bilingualDesc = $"{result.EnglishDescription} | {result.ArabicDescription}";

            column.ColumnDescription = bilingualDesc;
            column.DescriptionSource = forceReEnrich && column.DescriptionSource == DescriptionSource.AIGenerated
                ? DescriptionSource.AIGenerated
                : (column.DescriptionSource == DescriptionSource.UserDefined
                    ? DescriptionSource.AIEnhanced
                    : DescriptionSource.AIGenerated);
            column.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();
        }

        /// <summary>
        /// Extracts retry-after duration from error message (in milliseconds)
        /// Returns 0 if not found
        /// </summary>
        private int ExtractRetryAfterMs(string errorMessage)
        {
            if (string.IsNullOrWhiteSpace(errorMessage))
                return 0;

            // Try to extract from common patterns
            var match = RetryAfterRegex.Match(errorMessage);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var seconds))
            {
                return seconds * 1000; // Convert to milliseconds
            }

            // Check for "Retry-After: X" header format
            var headerMatch = Regex.Match(errorMessage, @"Retry-After:\s*(\d+)", RegexOptions.IgnoreCase);
            if (headerMatch.Success && int.TryParse(headerMatch.Groups[1].Value, out var headerSeconds))
            {
                return headerSeconds * 1000;
            }

            return 0;
        }

        #endregion

        #region 🔥 Gemini Batch Processing

        /// <summary>
        /// Result for batch enrichment with table name tracking
        /// </summary>
        private class BatchEnrichmentResult : EnrichmentResult
        {
            public string TableName { get; set; } = string.Empty;
        }

        /// <summary>
        /// 🔥 NEW: Enrich multiple tables in a single Gemini API call
        /// Includes global schema context (all 170 table names) for better understanding
        /// </summary>
        private async Task<Dictionary<Guid, BatchEnrichmentResult>> EnrichBatchAsync(
            List<DatabaseTable> batchTables,
            List<DatabaseTable> allTables,
            List<TableRelationship> allRelationships,
            string? databaseDescription)
        {
            var results = new Dictionary<Guid, BatchEnrichmentResult>();

            try
            {
                // Build global context - all table names in the database
                var globalTableNames = allTables.Select(t => t.TableName).ToList();
                var globalContext = string.Join(", ", globalTableNames);

                // Build batch table details
                var batchTableDetails = string.Join("\n\n", batchTables.Select(t =>
                {
                    var columns = t.Columns?.Take(5).Select(c => c.ColumnName).ToList() ?? new List<string>();
                    var relationships = allRelationships
                        .Where(r => r.SourceTableId == t.Id || r.TargetTableId == t.Id)
                        .Select(r =>
                        {
                            var otherTableId = r.SourceTableId == t.Id ? r.TargetTableId : r.SourceTableId;
                            var otherTable = allTables.FirstOrDefault(tbl => tbl.Id == otherTableId);
                            return otherTable != null ? $"→ {otherTable.TableName}" : "";
                        })
                        .Where(s => !string.IsNullOrEmpty(s))
                        .ToList();

                    return $@"TABLE: {t.TableName}
COLUMNS: {string.Join(", ", columns)}
RELATIONSHIPS: {(relationships.Any() ? string.Join(", ", relationships) : "None")}";
                }));

                var prompt = $@"You are an expert database analyst. Generate bilingual business descriptions for {batchTables.Count} database tables.

DATABASE OVERVIEW:
- Database: {databaseDescription ?? "Enterprise Database"}
- Total Tables in Database: {allTables.Count}
- All Table Names: {globalContext}

TABLES TO DESCRIBE (Batch of {batchTables.Count}):
{batchTableDetails}

TASK: For EACH table above, generate:
1. English business description (what entity it represents, what data it stores)
2. Arabic business description (professional, natural Arabic)
3. Confidence score (0.0-1.0) based on clarity of table name and relationships

RULES:
- English: Clear business terms, not technical jargon
- Arabic: Professional, natural-sounding Arabic (not literal translation)
- Consider the global schema context - how does this table fit in the overall database?
- Use relationship patterns to infer business meaning
- For encoded names (e.g., HIST_CONN_REGISTER), infer from naming patterns and related tables
- Confidence: High (0.85+) for obvious names, lower for ambiguous ones

RESPOND WITH STRICT JSON ONLY:
{{
  ""tables"": [
    {{
      ""tableName"": ""EXACT_TABLE_NAME"",
      ""englishDescription"": ""Clear business description"",
      ""arabicDescription"": ""وصف احترافي بالعربية"",
      ""confidenceScore"": 0.90
    }}
  ]
}}";

                _logger.LogInformation(
                    "🤖 Sending batch of {Count} tables to Gemini Flash | Global context: {GlobalTables} tables",
                    batchTables.Count, allTables.Count);

                // 🛡️ Retry logic for 429 TooManyRequests
                LLMChatResponse? response = null;
                int retryCount = 0;
                bool success = false;

                while (!success && retryCount <= MaxRetries)
                {
                    try
                    {
                        response = await _geminiClient.SendAsync(new LLMChatRequest
                        {
                            SystemPrompt = "You are a database schema analyst. Generate accurate, bilingual business descriptions. Always respond with valid JSON.",
                            UserPrompt = prompt,
                            Temperature = 0.2,
                            MaxTokens = GeminiMaxOutputTokens,
                            Model = "gemini-2.0-flash"  // Use Flash for high throughput
                        });
                        success = true;
                    }
                    catch (HttpRequestException ex) when (ex.Message.Contains("429") || ex.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        retryCount++;
                        if (retryCount > MaxRetries)
                        {
                            _logger.LogError("❌ Max retries ({Max}) exceeded for 429 error. Giving up on this batch.", MaxRetries);
                            return results; // Return empty results for this batch
                        }

                        // Extract retry-after from error message if present
                        var retryAfterMs = ExtractRetryAfterMs(ex.Message);
                        var waitTime = retryAfterMs > 0 ? retryAfterMs : 5000 * retryCount; // Default: 5s, 10s, 15s

                        _logger.LogWarning(
                            "⚠️ Gemini rate limit (429) hit. Waiting {WaitMs}ms before retry {Current}/{Max}...",
                            waitTime, retryCount, MaxRetries);

                        await Task.Delay(waitTime);
                    }
                    catch (Exception ex)
                    {
                        // Non-retryable error
                        _logger.LogError(ex, "❌ Non-retryable error in batch enrichment. Skipping batch.");
                        return results;
                    }
                }

                if (response == null || string.IsNullOrWhiteSpace(response.Content))
                {
                    _logger.LogWarning("Gemini returned empty response for batch after {Retries} retries", retryCount);
                    return results;
                }

                // Parse batch response
                var batchResults = ParseBatchEnrichmentResponse(response.Content);
                
                foreach (var result in batchResults)
                {
                    var matchingTable = batchTables.FirstOrDefault(t => t.TableName == result.TableName);
                    if (matchingTable != null)
                    {
                        results[matchingTable.Id] = result;
                    }
                }

                _logger.LogInformation(
                    "✅ Batch completed | Parsed: {Parsed}/{Expected} tables",
                    results.Count, batchTables.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Batch enrichment failed for {Count} tables", batchTables.Count);
            }

            return results;
        }

        /// <summary>
        /// Parse batch enrichment response with multiple tables
        /// </summary>
        private List<BatchEnrichmentResult> ParseBatchEnrichmentResponse(string json)
        {
            var results = new List<BatchEnrichmentResult>();

            try
            {
                // Clean up potential markdown
                json = json.Replace("```json", "").Replace("```", "").Trim();

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("tables", out var tablesArray) && tablesArray.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tableElement in tablesArray.EnumerateArray())
                    {
                        var tableName = GetJsonString(tableElement, "tableName") ??
                                       GetJsonString(tableElement, "tablename") ??
                                       GetJsonString(tableElement, "TableName") ?? "";

                        if (string.IsNullOrWhiteSpace(tableName)) continue;

                        var result = new BatchEnrichmentResult
                        {
                            TableName = tableName,
                            EnglishDescription = GetJsonString(tableElement, "englishDescription") ??
                                                GetJsonString(tableElement, "EnglishDescription") ??
                                                "No description",
                            ArabicDescription = GetJsonString(tableElement, "arabicDescription") ??
                                               GetJsonString(tableElement, "ArabicDescription") ??
                                               "لا يوجد وصف",
                            ConfidenceScore = GetJsonDouble(tableElement, "confidenceScore")
                        };

                        results.Add(result);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to parse batch response: {Json}", json.Substring(0, Math.Min(500, json.Length)));
            }

            return results;
        }

        #endregion
    }
}
