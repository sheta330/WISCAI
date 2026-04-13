using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace WISC.AI.Mind
{
    /// <summary>
    /// SQL Generator - The Brain
    /// Converts natural language (including Arabic) to SQL
    /// ZERO DATABASE DEPENDENCIES
    /// </summary>
    public class SqlGenerator : ISqlGenerator
    {
        private readonly ILogger<SqlGenerator>? _logger;
        private readonly ISchemaFormatter _schemaFormatter;
        private readonly IPromptBuilder _promptBuilder;
        private readonly ISqlValidator _validator;

        public SqlGenerator(
            ILogger<SqlGenerator>? logger = null,
            ISchemaFormatter? schemaFormatter = null,
            IPromptBuilder? promptBuilder = null,
            ISqlValidator? validator = null)
        {
            _logger = logger;
            _schemaFormatter = schemaFormatter ?? new SchemaFormatter();
            _promptBuilder = promptBuilder ?? new PromptBuilder();
            _validator = validator ?? new SqlValidator();
        }

        /// <summary>
        /// 🎯 THE KEY FUNCTION: Generate SQL from schema + prompt
        /// NO DATABASE CONNECTION NEEDED!
        /// </summary>
        public async Task<SqlGenerationResult> GenerateSqlAsync(
            string rawSchemaJson,
            string userPrompt,
            CancellationToken cancellationToken = default)
        {
            return await GenerateSqlAsync(
                rawSchemaJson, 
                userPrompt, 
                new GenerationOptions(), 
                cancellationToken);
        }

        public async Task<SqlGenerationResult> GenerateSqlAsync(
            string rawSchemaJson,
            string userPrompt,
            DatabaseType databaseType,
            CancellationToken cancellationToken = default)
        {
            var options = new GenerationOptions { DatabaseType = databaseType };
            return await GenerateSqlAsync(rawSchemaJson, userPrompt, options, cancellationToken);
        }

        public async Task<SqlGenerationResult> GenerateSqlAsync(
            string rawSchemaJson,
            string userPrompt,
            GenerationOptions options,
            CancellationToken cancellationToken = default)
        {
            var stopwatch = Stopwatch.StartNew();
            var result = new SqlGenerationResult();

            try
            {
                _logger?.LogDebug("Generating SQL for prompt: {Prompt}", userPrompt);

                // Step 1: Detect language
                result.DetectedLanguage = _promptBuilder.DetectLanguage(userPrompt);
                _logger?.LogDebug("Detected language: {Language}", result.DetectedLanguage);

                // Step 2: Validate schema
                var schemaValidation = _schemaFormatter.ValidateSchema(rawSchemaJson);
                if (!schemaValidation.IsValid)
                {
                    result.Success = false;
                    result.ErrorMessage = $"Invalid schema: {string.Join(", ", schemaValidation.Errors)}";
                    result.FallbackMessage = KhaledAiDefaults.GetFallbackMessage(result.DetectedLanguage);
                    return result;
                }

                // Step 3: Format schema for LLM
                var formattedSchema = _schemaFormatter.FormatForLlm(rawSchemaJson);

                // Step 4: Build system prompt
                var systemPrompt = _promptBuilder.BuildSystemPrompt(formattedSchema, options.Language);

                // Step 5: Enhance user prompt if needed
                var enhancedPrompt = result.DetectedLanguage == "ar" 
                    ? _promptBuilder.TranslateArabicTerms(userPrompt)
                    : userPrompt;

                // Step 6: Call LLM (Simulated for now - in production this calls Gemini API)
                var generatedSql = await CallLlmAsync(systemPrompt, enhancedPrompt, options, cancellationToken);

                if (string.IsNullOrWhiteSpace(generatedSql))
                {
                    result.Success = false;
                    result.WasAmbiguous = true;
                    result.FallbackMessage = KhaledAiDefaults.GetFallbackMessage(result.DetectedLanguage);
                    result.ErrorMessage = "Unable to generate SQL from prompt";
                    return result;
                }

                // Step 7: Check for ERROR marker (ambiguous prompt)
                if (generatedSql.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
                {
                    result.Success = false;
                    result.WasAmbiguous = true;
                    result.FallbackMessage = KhaledAiDefaults.GetFallbackMessage(result.DetectedLanguage);
                    result.ErrorMessage = generatedSql;
                    return result;
                }

                // Step 8: Clean the SQL
                generatedSql = _validator.Sanitize(generatedSql);
                result.GeneratedSql = generatedSql;

                // Step 9: Validate if requested
                if (options.ValidateOutput)
                {
                    result.Validation = _validator.ValidateAgainstSchema(generatedSql, rawSchemaJson);
                    result.Success = result.Validation.IsValid;
                }
                else
                {
                    result.Success = true;
                }

                // Step 10: Detect intent and references
                result.DetectedIntent = DetectIntent(generatedSql);
                result.ReferencedTables = ExtractTableReferences(generatedSql, rawSchemaJson);

                _logger?.LogInformation(
                    "SQL generated successfully | Intent: {Intent} | Tables: {Tables} | Lang: {Lang}",
                    result.DetectedIntent,
                    string.Join(", ", result.ReferencedTables),
                    result.DetectedLanguage);
            }
            catch (OperationCanceledException)
            {
                result.Success = false;
                result.ErrorMessage = "Generation was cancelled";
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error generating SQL");
                result.Success = false;
                result.ErrorMessage = ex.Message;
                result.FallbackMessage = KhaledAiDefaults.GetFallbackMessage(result.DetectedLanguage);
            }
            finally
            {
                stopwatch.Stop();
                result.ProcessingTimeMs = stopwatch.ElapsedMilliseconds;
            }

            return result;
        }

        /// <summary>
        /// Batch generate multiple queries
        /// </summary>
        public async Task<IReadOnlyList<SqlGenerationResult>> GenerateBatchAsync(
            string rawSchemaJson,
            IReadOnlyList<string> userPrompts,
            CancellationToken cancellationToken = default)
        {
            var results = new List<SqlGenerationResult>();

            foreach (var prompt in userPrompts)
            {
                var result = await GenerateSqlAsync(rawSchemaJson, prompt, cancellationToken);
                results.Add(result);
            }

            return results;
        }

        /// <summary>
        /// Simulated LLM call - in production this calls Gemini API
        /// For demo purposes, implements pattern matching for common Arabic queries
        /// </summary>
        private async Task<string> CallLlmAsync(
            string systemPrompt, 
            string userPrompt, 
            GenerationOptions options,
            CancellationToken cancellationToken)
        {
            // In production, this would call:
            // - Gemini API (Khaled's default)
            // - OpenAI
            // - Azure OpenAI
            // - Or local model

            // For demo/standalone mode, use pattern matching
            var sql = PatternMatchGenerate(userPrompt, systemPrompt);
            
            // Simulate async operation
            await Task.Delay(10, cancellationToken);

            return sql;
        }

        /// <summary>
        /// Pattern-based generation for demo/standalone mode
        /// Handles common Arabic business queries
        /// </summary>
        private string PatternMatchGenerate(string prompt, string schemaContext)
        {
            var lowerPrompt = prompt.ToLowerInvariant();

            // Arabic patterns
            var arabicPatterns = new Dictionary<string, string[]>
            {
                // "هات/أرني/اعرض كل" = "Show me all"
                { @"SELECT \* FROM Products", new[] { 
                    "هات", "أرني", "اعرض", "عرض", "كل", "المنتجات", 
                    "هات لي", "أرني كل", "show me", "get all", "list all", "display all" 
                }},

                // "سعر أكبر/أعلى/فوق من X" = "Price greater than X"
                { @"SELECT \* FROM Products WHERE Price > ", new[] { 
                    "سعر أكبر", "سعر أعلى", "سعر فوق", "أكبر من", "أعلى من", "فوق",
                    "price greater", "price above", "price more than", 
                    "price >", "expensive than", "higher than"
                }},

                // "سعر أقل/أصغر/تحت من X" = "Price less than X"
                { @"SELECT \* FROM Products WHERE Price < ", new[] { 
                    "سعر أقل", "سعر أصغر", "سعر تحت", "أقل من", "أصغر من", "تحت",
                    "price less", "price below", "price under", "price <", "cheaper than"
                }},

                // "كمية/مخزون أكبر من X" = "Stock greater than X"
                { @"SELECT \* FROM Products WHERE Stock > ", new[] { 
                    "كمية أكبر", "مخزون أكبر", "كمية فوق", "متوفر أكثر",
                    "stock greater", "quantity greater", "in stock more", "available more than"
                }},

                // "باقي/متوفر في المخزون" = "In stock"
                { @"SELECT \* FROM Products WHERE Stock > 0", new[] { 
                    "متوفر", "باقي", "في المخزون", "available", "in stock"
                }},

                // "اسم يحتوي/يبدأ بـ/ينتهي بـ" = "Name contains/starts with/ends with"
                { @"SELECT \* FROM Products WHERE Name LIKE '%", new[] { 
                    "اسم يحتوي", "اسم فيه", "يبدأ ب", "ينتهي ب",
                    "name contains", "name starts with", "name ends with", "name like"
                }},
            };

            // Extract number if present
            var numberMatch = Regex.Match(prompt, @"\d+");
            var number = numberMatch.Success ? numberMatch.Value : "100";

            // Try Arabic patterns first
            foreach (var pattern in arabicPatterns)
            {
                if (pattern.Value.Any(p => lowerPrompt.Contains(p.ToLowerInvariant())))
                {
                    var sql = pattern.Key;
                    
                    // Add number comparison if needed
                    if (sql.Contains(" > ") || sql.Contains(" < "))
                    {
                        sql += number;
                    }
                    
                    // Add string comparison if LIKE
                    if (sql.Contains("LIKE"))
                    {
                        // Extract the search term
                        var term = ExtractSearchTerm(prompt);
                        sql = $"SELECT * FROM Products WHERE Name LIKE '%{term}%'";
                    }

                    return sql;
                }
            }

            // Check for specific table mentions
            if (lowerPrompt.Contains("product") || lowerPrompt.Contains("منتج"))
            {
                return "SELECT * FROM Products";
            }

            // Ambiguous - return error for fallback
            return $"ERROR: {KhaledAiDefaults.ArabicFallbackMessage}";
        }

        private string ExtractSearchTerm(string prompt)
        {
            // Try to extract the search term from the prompt
            // This is a simplified version
            var words = prompt.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 3)
            {
                // Last word might be the search term
                return words[^1].Trim('\'', '"', '"', '"');
            }
            return "search_term";
        }

        private string DetectIntent(string sql)
        {
            var upper = sql.ToUpperInvariant();
            if (upper.StartsWith("SELECT")) return "QUERY";
            if (upper.StartsWith("INSERT")) return "CREATE";
            if (upper.StartsWith("UPDATE")) return "MODIFY";
            if (upper.StartsWith("DELETE")) return "DELETE";
            if (upper.StartsWith("COUNT") || upper.Contains("COUNT(*)")) return "AGGREGATE";
            return "UNKNOWN";
        }

        private IReadOnlyList<string> ExtractTableReferences(string sql, string schemaJson)
        {
            var tables = new List<string>();
            var upper = sql.ToUpperInvariant();

            // Simple pattern matching - in production, use proper SQL parser
            var fromMatch = Regex.Match(sql, @"FROM\s+(\w+)", RegexOptions.IgnoreCase);
            if (fromMatch.Success)
                tables.Add(fromMatch.Groups[1].Value);

            var joinMatches = Regex.Matches(sql, @"JOIN\s+(\w+)", RegexOptions.IgnoreCase);
            foreach (Match match in joinMatches)
            {
                tables.Add(match.Groups[1].Value);
            }

            return tables.Distinct().ToList();
        }
    }
}
