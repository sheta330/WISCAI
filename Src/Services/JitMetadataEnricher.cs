using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.DynamicAgents.LLM;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// Just-in-Time Metadata Enricher using Groq
    /// Optimized for speed: enriches 1-3 tables in a single API call
    /// Never overwrites user-defined descriptions
    /// </summary>
    public class JitMetadataEnricher : IJitMetadataEnricher
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly ILLMClient _llmClient; // GroqLLMClient via DI
        private readonly ILogger<JitMetadataEnricher> _logger;

        // Safety limits
        private const int MaxTablesPerBatch = 3;
        private const int MaxTokensPerRequest = 2000;
        private const double MinConfidenceThreshold = 0.7;

        public JitMetadataEnricher(
            WiscMindDbContext dbContext,
            ILLMClient llmClient,
            ILogger<JitMetadataEnricher> logger)
        {
            _dbContext = dbContext;
            _llmClient = llmClient;
            _logger = logger;
        }

        /// <summary>
        /// Check if a table is eligible for JIT enrichment
        /// Safety: Never overwrite UserDefined descriptions
        /// </summary>
        public bool IsEligibleForJitEnrichment(DatabaseTable table)
        {
            // Never touch user-defined descriptions
            if (table.DescriptionSource == DescriptionSource.UserDefined)
                return false;

            // Eligible if empty, unknown, or default
            if (string.IsNullOrWhiteSpace(table.TableDescription))
                return true;

            if (table.DescriptionSource == DescriptionSource.Unknown)
                return true;

            // Check if it's a default/generic description
            var desc = table.TableDescription?.Trim() ?? "";
            if (desc.StartsWith("Table ", StringComparison.OrdinalIgnoreCase))
                return true;

            if (desc.Length < 20) // Likely auto-generated placeholder
                return true;

            return false;
        }

        /// <summary>
        /// Enrich 1-3 tables via Groq in a single request
        /// Optimized for speed: max 3 tables to stay under TPM limits
        /// </summary>
        public async Task<JitEnrichmentResult> EnrichTablesAsync(
            List<DatabaseTable> tablesToEnrich,
            List<DatabaseTable> allDatabaseTables,
            string? databaseDescription)
        {
            var stopwatch = Stopwatch.StartNew();
            var result = new JitEnrichmentResult();

            try
            {
                // Safety: Limit to max 3 tables
                var limitedTables = tablesToEnrich.Take(MaxTablesPerBatch).ToList();
                
                if (limitedTables.Count == 0)
                {
                    _logger.LogInformation("No tables to enrich");
                    return result;
                }

                if (tablesToEnrich.Count > MaxTablesPerBatch)
                {
                    _logger.LogWarning(
                        "Too many tables ({Total}) for JIT enrichment, limiting to {Max}",
                        tablesToEnrich.Count, MaxTablesPerBatch);
                }

                _logger.LogInformation(
                    "🚀 JIT Enrichment started | Tables: {Count} | Database: {DbDescription}",
                    limitedTables.Count, databaseDescription ?? "Unknown");

                // Build optimized prompt for Groq
                var prompt = BuildOptimizedPrompt(limitedTables, allDatabaseTables, databaseDescription);

                // Call Groq with optimized settings
                var llmResponse = await _llmClient.SendAsync(new LLMChatRequest
                {
                    SystemPrompt = "You are a database schema analyst. Generate concise, accurate bilingual descriptions. Return valid JSON only.",
                    UserPrompt = prompt,
                    Temperature = 0.2,
                    MaxTokens = MaxTokensPerRequest,
                    Model = "llama-3.1-8b-instant"  // Groq fast model
                });

                // Parse response
                var enrichmentResults = ParseBatchResponse(llmResponse.Content);

                // Save results to database
                foreach (var enriched in enrichmentResults)
                {
                    var table = limitedTables.FirstOrDefault(t => t.TableName == enriched.TableName);
                    if (table == null) continue;

                    if (enriched.ConfidenceScore >= MinConfidenceThreshold)
                    {
                        await SaveEnrichmentAsync(table, enriched);
                        result.TablesEnriched++;
                        result.EnrichedTableNames.Add(table.TableName);
                        
                        _logger.LogInformation(
                            "✅ JIT Enriched: {Table} | Confidence: {Confidence:F2}",
                            table.TableName, enriched.ConfidenceScore);
                    }
                    else
                    {
                        result.TablesFailed++;
                        result.FailedTableNames.Add(table.TableName);
                        
                        _logger.LogWarning(
                            "⚠️ Low confidence for {Table}: {Confidence:F2}",
                            table.TableName, enriched.ConfidenceScore);
                    }
                }

                stopwatch.Stop();
                result.DurationMs = stopwatch.ElapsedMilliseconds;

                _logger.LogInformation(
                    "⏱️ JIT Enrichment completed | Success: {Success}/{Total} | Time: {Ms}ms",
                    result.TablesEnriched, limitedTables.Count, result.DurationMs);

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                result.DurationMs = stopwatch.ElapsedMilliseconds;
                
                _logger.LogError(ex, "❌ JIT Enrichment failed after {Ms}ms", result.DurationMs);
                
                // Mark all as failed
                result.TablesFailed = tablesToEnrich.Take(MaxTablesPerBatch).Count();
                result.FailedTableNames = tablesToEnrich.Take(MaxTablesPerBatch).Select(t => t.TableName).ToList();
                
                return result;
            }
        }

        /// <summary>
        /// Build optimized prompt for Groq (concise to minimize tokens)
        /// </summary>
        private string BuildOptimizedPrompt(
            List<DatabaseTable> tablesToEnrich,
            List<DatabaseTable> allDatabaseTables,
            string? databaseDescription)
        {
            var allTableNames = allDatabaseTables.Select(t => t.TableName).ToList();
            
            var tablesSection = string.Join("\n", tablesToEnrich.Select(t =>
            {
                var columns = t.Columns?.Take(5).Select(c => c.ColumnName).ToList() ?? new List<string>();
                return $"- {t.TableName} (columns: {string.Join(", ", columns)})";
            }));

            return $@"DATABASE: {databaseDescription ?? "Enterprise Database"} ({allDatabaseTables.Count} tables)

TABLES TO DESCRIBE ({tablesToEnrich.Count}):
{tablesSection}

ALL TABLE NAMES (context): {string.Join(", ", allTableNames.Take(50))}

For each table, provide:
1. Business entity description (English)
2. Professional Arabic description  
3. Confidence (0.0-1.0)

Respond with JSON:
{{
  ""tables"": [
    {{""tableName"": ""NAME"", ""englishDescription"": ""desc"", ""arabicDescription"": ""وصف"", ""confidenceScore"": 0.85}}
  ]
}}";
        }

        // Regex to extract JSON object from text (handles markdown blocks and extra text)
        private static readonly Regex JsonObjectRegex = new Regex(
            @"\{[\s\S]*?""tables""\s*:\s*\[[\s\S]*?\]\s*\}",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex JsonBlockRegex = new Regex(
            @"```json\s*([\s\S]*?)\s*```",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Parse batch enrichment response from Groq with robust extraction
        /// Handles: markdown blocks, extra text, partial JSON, case variations
        /// </summary>
        private List<JitTableResult> ParseBatchResponse(string? response)
        {
            var results = new List<JitTableResult>();

            if (string.IsNullOrWhiteSpace(response))
                return results;

            try
            {
                // Extract JSON using multiple strategies
                var json = ExtractJsonFromResponse(response);

                if (string.IsNullOrWhiteSpace(json))
                {
                    _logger.LogWarning("Could not extract valid JSON from Groq response: {Preview}",
                        response.Substring(0, Math.Min(100, response.Length)));
                    return results;
                }

                _logger.LogDebug("Extracted JSON: {Json}", json.Substring(0, Math.Min(200, json.Length)));

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("tables", out var tablesArray))
                {
                    foreach (var tableElement in tablesArray.EnumerateArray())
                    {
                        var tableName = GetStringProperty(tableElement, "tableName");
                        if (string.IsNullOrWhiteSpace(tableName)) continue;

                        results.Add(new JitTableResult
                        {
                            TableName = tableName,
                            EnglishDescription = GetStringProperty(tableElement, "englishDescription") ?? "No description",
                            ArabicDescription = GetStringProperty(tableElement, "arabicDescription") ?? "لا يوجد وصف",
                            ConfidenceScore = GetDoubleProperty(tableElement, "confidenceScore")
                        });
                    }
                }
                else
                {
                    _logger.LogWarning("JSON response missing 'tables' array: {Preview}",
                        json.Substring(0, Math.Min(200, json.Length)));
                }
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "JSON parsing failed for JIT response. Raw: {Raw}",
                    response?.Substring(0, Math.Min(300, response?.Length ?? 0)));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error parsing JIT response: {Preview}",
                    response?.Substring(0, Math.Min(200, response?.Length ?? 0)));
            }

            return results;
        }

        /// <summary>
        /// Extracts JSON from response using multiple fallback strategies
        /// </summary>
        private string? ExtractJsonFromResponse(string response)
        {
            // Strategy 1: Try to extract from markdown code block ```json ... ```
            var blockMatch = JsonBlockRegex.Match(response);
            if (blockMatch.Success)
            {
                var content = blockMatch.Groups[1].Value.Trim();
                if (IsValidJsonObject(content))
                    return content;
            }

            // Strategy 2: Try to find JSON object with "tables" array
            var objectMatch = JsonObjectRegex.Match(response);
            if (objectMatch.Success)
            {
                var content = objectMatch.Value.Trim();
                if (IsValidJsonObject(content))
                    return content;
            }

            // Strategy 3: Clean markdown and try direct parse
            var cleaned = response
                .Replace("```json", "")
                .Replace("```", "")
                .Trim();

            // Find first { and last }
            var start = cleaned.IndexOf('{');
            var end = cleaned.LastIndexOf('}');

            if (start >= 0 && end > start)
            {
                var possibleJson = cleaned.Substring(start, end - start + 1);
                if (IsValidJsonObject(possibleJson))
                    return possibleJson;
            }

            // Strategy 4: Try the whole cleaned string
            if (IsValidJsonObject(cleaned))
                return cleaned;

            return null;
        }

        /// <summary>
        /// Quick validation if a string looks like a valid JSON object
        /// </summary>
        private bool IsValidJsonObject(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;

            text = text.Trim();

            // Must start with { and end with }
            if (!text.StartsWith("{") || !text.EndsWith("}"))
                return false;

            // Try to parse to validate
            try
            {
                using var doc = JsonDocument.Parse(text);
                return doc.RootElement.ValueKind == JsonValueKind.Object;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Save enrichment to database with proper DescriptionSource tracking
        /// </summary>
        private async Task SaveEnrichmentAsync(DatabaseTable table, JitTableResult result)
        {
            // Build bilingual description
            var bilingualDesc = $"{result.EnglishDescription} | {result.ArabicDescription}";

            // 🛡️ EF Core Tracking Fix: Check if entity is already tracked and detach if needed
            var existingEntry = _dbContext.ChangeTracker.Entries<DatabaseTable>()
                .FirstOrDefault(e => e.Entity.Id == table.Id);

            if (existingEntry != null)
            {
                _logger.LogDebug("Detaching already tracked entity for table {Table}", table.TableName);
                existingEntry.State = EntityState.Detached;
            }

            // Update table
            table.TableDescription = bilingualDesc;
            table.DescriptionSource = DescriptionSource.AIGenerated;
            table.UpdatedAt = DateTime.UtcNow;

            _dbContext.DatabaseTables.Update(table);
            await _dbContext.SaveChangesAsync();

            _logger.LogDebug("Saved JIT enrichment for {Table}", table.TableName);
        }

        private string? GetStringProperty(JsonElement element, string propertyName)
        {
            if (element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString();
            
            // Try case-insensitive fallback
            var lowerName = propertyName.ToLowerInvariant();
            foreach (var prop2 in element.EnumerateObject())
            {
                if (prop2.Name.ToLowerInvariant() == lowerName && prop2.Value.ValueKind == JsonValueKind.String)
                    return prop2.Value.GetString();
            }
            
            return null;
        }

        private double GetDoubleProperty(JsonElement element, string propertyName)
        {
            if (element.TryGetProperty(propertyName, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.Number)
                    return prop.GetDouble();
                if (prop.ValueKind == JsonValueKind.String && double.TryParse(prop.GetString(), out var val))
                    return val;
            }
            
            // Try case-insensitive
            var lowerName = propertyName.ToLowerInvariant();
            foreach (var prop2 in element.EnumerateObject())
            {
                if (prop2.Name.ToLowerInvariant() == lowerName)
                {
                    if (prop2.Value.ValueKind == JsonValueKind.Number)
                        return prop2.Value.GetDouble();
                    if (prop2.Value.ValueKind == JsonValueKind.String && double.TryParse(prop2.Value.GetString(), out var val))
                        return val;
                }
            }
            
            return 0.5; // Default confidence
        }

        /// <summary>
        /// Internal result class for parsing
        /// </summary>
        private class JitTableResult
        {
            public string TableName { get; set; } = string.Empty;
            public string EnglishDescription { get; set; } = string.Empty;
            public string ArabicDescription { get; set; } = string.Empty;
            public double ConfidenceScore { get; set; }
        }
    }
}
