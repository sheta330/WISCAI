using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Infrastructure.Data;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.DynamicAgents.LLM;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// Intent Context Provider - Dynamic intent mapping based on database metadata
    /// Task 3: Provides available business actions from BusinessRules table
    /// </summary>
    public class IntentContextProvider : IIntentContextProvider
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly ILogger<IntentContextProvider> _logger;

        // Default intents that are always available (domain-agnostic)
        private static readonly List<AvailableIntent> DefaultIntents = new()
        {
            new()
            {
                IntentName = "GENERIC_ANALYTICS",
                Description = "General data analysis, reports, and queries based on schema relationships",
                ExampleQueries = new() { "show me the data", "generate a report", "what's the summary" },
                RelatedTables = new(), // Dynamic based on query
                RequiresWrite = false,
                Complexity = "moderate"
            },
            new()
            {
                IntentName = "SCHEMA_QUERY",
                Description = "Query about database structure, tables, or columns",
                ExampleQueries = new() { "what tables do you have", "show me the schema", "describe the structure" },
                RelatedTables = new(),
                RequiresWrite = false,
                Complexity = "simple"
            },
            new()
            {
                IntentName = "GENERAL_GREETING",
                Description = "Hello, greetings, welcome messages",
                ExampleQueries = new() { "hello", "hi", "good morning" },
                RelatedTables = new(),
                RequiresWrite = false,
                Complexity = "simple"
            }
        };

        public IntentContextProvider(
            WiscMindDbContext dbContext,
            ILogger<IntentContextProvider> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }

        /// <summary>
        /// Get available intents from BusinessRules table + default intents
        /// </summary>
        public async Task<IReadOnlyList<AvailableIntent>> GetAvailableIntentsAsync(Guid databaseId)
        {
            _logger.LogDebug("Fetching available intents for database: {DatabaseId}", databaseId);

            // Fetch intent-specific business rules from database
            var intentRules = await _dbContext.IntentBusinessRules
                .AsNoTracking()
                .Where(r => r.DatabaseId == databaseId && r.IsActive)
                .OrderBy(r => r.Priority)
                .ToListAsync();

            // Convert IntentBusinessRule to AvailableIntent
            var dynamicIntents = intentRules.Select(rule => new AvailableIntent
            {
                IntentName = rule.IntentName,
                Description = rule.RuleDescription,
                ExampleQueries = new List<string>(), // Could be stored in a separate column
                RelatedTables = ParseTableContext(rule.TableContext),
                RequiresWrite = IsWriteIntent(rule.IntentName),
                Complexity = InferComplexity(rule.IntentName)
            }).ToList();

            // Combine with default intents (defaults are fallback if no specific rules)
            var allIntents = dynamicIntents.Any() 
                ? dynamicIntents.Concat(DefaultIntents).ToList()
                : DefaultIntents;

            _logger.LogInformation(
                "Available intents for database {DatabaseId}: {DynamicCount} dynamic + {DefaultCount} default = {TotalCount} total",
                databaseId,
                dynamicIntents.Count,
                DefaultIntents.Count,
                allIntents.Count);

            return allIntents;
        }

        /// <summary>
        /// Get database schema context (table names) for intent classification
        /// </summary>
        public async Task<DatabaseSchemaContext> GetSchemaContextAsync(Guid databaseId)
        {
            var database = await _dbContext.DatabasesRegistry
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == databaseId);

            var tableNames = await _dbContext.DatabaseTables
                .AsNoTracking()
                .Where(t => t.DatabaseId == databaseId)
                .Select(t => t.TableName)
                .ToListAsync();

            // Infer domain hint from table names
            var domainHint = InferDomainFromTables(tableNames);

            _logger.LogDebug(
                "Schema context for {DatabaseId}: {TableCount} tables, domain: {Domain}",
                databaseId, tableNames.Count, domainHint ?? "unknown");

            return new DatabaseSchemaContext
            {
                DatabaseId = databaseId,
                DatabaseName = database?.DbName ?? "Unknown",
                TableNames = tableNames,
                DomainHint = domainHint
            };
        }

        /// <summary>
        /// Build dynamic system prompt for intent classifier
        /// </summary>
        public async Task<string> BuildDynamicSystemPromptAsync(Guid databaseId)
        {
            var intents = await GetAvailableIntentsAsync(databaseId);
            var schemaContext = await GetSchemaContextAsync(databaseId);

            var intentList = string.Join("\n", intents.Select(i =>
                $"- {i.IntentName}: {i.Description}"));

            var tableList = schemaContext.TableNames.Any()
                ? string.Join("\n", schemaContext.TableNames.Select(t => $"- {t}"))
                : "- (Tables will be available at runtime)";

            var domainContext = schemaContext.DomainHint != null
                ? $"\nDOMAIN CONTEXT: This appears to be a {schemaContext.DomainHint} database."
                : "";

            // Build the dynamic system prompt
            var prompt = $@"You are a precise Intent Classifier for a Universal AI-Analytics System.

TASK: Analyze user voice input and return STRICT JSON with intent classification and required database tables.

AVAILABLE INTENTS (Database-Specific):
{intentList}

IMPORTANT RULES:
1. If the user query matches one of the AVAILABLE INTENTS above, use that intent
2. If no specific intent matches, DEFAULT TO: GENERIC_ANALYTICS (schema-driven analysis)
3. Confidence must be 0.0 to 1.0
4. Set RequiresComplexAnalysis=true for: TRANSACTION_WRITE, complex reports, multi-table joins
5. Always extract entities: CONTACT (name), PRODUCT (item), AMOUNT (number), DATE, QUANTITY
6. ALSO extract any column names mentioned in the query
7. For Arabic input, extract original Arabic text in entities
8. Respond ONLY with valid JSON, no markdown

DATABASE TABLES (return ONLY relevant ones from this list):
{tableList}
{domainContext}

REQUIRED JSON FORMAT:
{{
  ""PrimaryIntent"": ""GENERIC_ANALYTICS"",
  ""ConfidenceScore"": 0.92,
  ""RequiredTables"": [""Table1"", ""Table2""],
  ""MentionedColumns"": [""Column1"", ""Column2""],
  ""Intents"": [{{""Type"": ""GENERIC_ANALYTICS"", ""Confidence"": 0.92, ""ExtractedText"": ""query text"", ""Priority"": 1}}],
  ""Entities"": [
    {{""Type"": ""CONTACT"", ""Value"": ""name"", ""OriginalText"": ""original"", ""Confidence"": 0.92, ""IsResolved"": false, ""ResolvedId"": null}}
  ],
  ""RequiresComplexAnalysis"": false,
  ""ComplexityReason"": ""Simple schema-based query""
}}
";

            _logger.LogDebug("Built dynamic system prompt for database {DatabaseId}", databaseId);

            return prompt;
        }

        #region Helper Methods

        private List<string> ParseTableContext(string? tableContext)
        {
            if (string.IsNullOrWhiteSpace(tableContext))
                return new List<string>();

            return tableContext
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .ToList();
        }

        private bool IsWriteIntent(string intentName)
        {
            var writeKeywords = new[] { "WRITE", "CREATE", "INSERT", "UPDATE", "DELETE", "SALE", "PURCHASE", "TRANSFER" };
            return writeKeywords.Any(kw => intentName.ToUpper().Contains(kw));
        }

        private string InferComplexity(string intentName)
        {
            var complexKeywords = new[] { "REPORT", "ANALYTICS", "MULTI", "COMPLEX", "JOIN" };
            var moderateKeywords = new[] { "QUERY", "SEARCH", "FILTER", "SALE", "PURCHASE" };

            if (complexKeywords.Any(kw => intentName.ToUpper().Contains(kw)))
                return "complex";
            if (moderateKeywords.Any(kw => intentName.ToUpper().Contains(kw)))
                return "moderate";
            return "simple";
        }

        private string? InferDomainFromTables(List<string> tableNames)
        {
            var lowerTables = tableNames.Select(t => t.ToLower()).ToList();

            // Healthcare indicators
            if (lowerTables.Any(t => t.Contains("patient") || t.Contains("doctor") || t.Contains("medical") || t.Contains("prescription") || t.Contains("diagnosis")))
                return "healthcare";

            // Retail/ERP indicators
            if (lowerTables.Any(t => t.Contains("product") || t.Contains("sale") || t.Contains("inventory") || t.Contains("customer") || t.Contains("order")))
                return "retail";

            // Manufacturing indicators
            if (lowerTables.Any(t => t.Contains("production") || t.Contains("line") || t.Contains("defect") || t.Contains("batch") || t.Contains("machine")))
                return "manufacturing";

            // Finance indicators
            if (lowerTables.Any(t => t.Contains("account") || t.Contains("transaction") || t.Contains("ledger") || t.Contains("payment") || t.Contains("invoice")))
                return "finance";

            // Pharmacy indicators
            if (lowerTables.Any(t => t.Contains("drug") || t.Contains("medicine") || t.Contains("pharmacy") || t.Contains("prescription")))
                return "pharmacy";

            return null;
        }

        #endregion
    }
}
