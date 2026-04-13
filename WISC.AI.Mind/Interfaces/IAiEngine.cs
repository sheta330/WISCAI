using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WISC.AI.Mind
{
    /// <summary>
    /// AI Mind - Public Interfaces
    /// Zero database dependencies - pure translation layer
    /// </summary>

    // ═════════════════════════════════════════════════════════════════
    // 1. SQL GENERATOR - The Core: Schema + Prompt = SQL (NO DB!)
    // ═════════════════════════════════════════════════════════════════
    public interface ISqlGenerator
    {
        /// <summary>
        /// 🎯 THE KEY FUNCTION: Generate SQL from raw schema + prompt
        /// NO DATABASE CONNECTION NEEDED!
        /// </summary>
        Task<SqlGenerationResult> GenerateSqlAsync(
            string rawSchemaJson,    // ← Developer provides this
            string userPrompt,       // ← Can be in Arabic!
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Generate with specific database type hint
        /// </summary>
        Task<SqlGenerationResult> GenerateSqlAsync(
            string rawSchemaJson,
            string userPrompt,
            DatabaseType databaseType,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Generate with custom options
        /// </summary>
        Task<SqlGenerationResult> GenerateSqlAsync(
            string rawSchemaJson,
            string userPrompt,
            GenerationOptions options,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Batch generate multiple queries
        /// </summary>
        Task<IReadOnlyList<SqlGenerationResult>> GenerateBatchAsync(
            string rawSchemaJson,
            IReadOnlyList<string> userPrompts,
            CancellationToken cancellationToken = default);
    }

    // ═════════════════════════════════════════════════════════════════
    // 2. SCHEMA FORMATTER - Prepare schema for AI consumption
    // ═════════════════════════════════════════════════════════════════
    public interface ISchemaFormatter
    {
        /// <summary>
        /// Format JSON schema for LLM consumption
        /// </summary>
        string FormatForLlm(string rawSchemaJson);

        /// <summary>
        /// Format with minimal tokens (just essentials)
        /// </summary>
        string FormatMinimal(string rawSchemaJson);

        /// <summary>
        /// Format with full details (all columns, types, relationships)
        /// </summary>
        string FormatComplete(string rawSchemaJson);

        /// <summary>
        /// Format specific tables only
        /// </summary>
        string FormatSubset(string rawSchemaJson, IReadOnlyList<string> tableNames);

        /// <summary>
        /// Detect database type from schema
        /// </summary>
        DatabaseType DetectDatabaseType(string rawSchemaJson);

        /// <summary>
        /// Validate schema format
        /// </summary>
        SchemaValidationResult ValidateSchema(string rawSchemaJson);
    }

    // ═════════════════════════════════════════════════════════════════
    // 3. PROMPT BUILDER - Optimize prompts for better SQL
    // ═════════════════════════════════════════════════════════════════
    public interface IPromptBuilder
    {
        /// <summary>
        /// Build system prompt with schema context
        /// </summary>
        string BuildSystemPrompt(string rawSchemaJson, string language = "ar");

        /// <summary>
        /// Enhance user prompt with context
        /// </summary>
        string EnhancePrompt(string userPrompt, PromptContext context);

        /// <summary>
        /// Detect language of user prompt
        /// </summary>
        string DetectLanguage(string userPrompt);

        /// <summary>
        /// Translate Arabic technical terms to SQL concepts
        /// </summary>
        string TranslateArabicTerms(string arabicPrompt);

        /// <summary>
        /// Extract mentioned entities (tables, columns) from prompt
        /// </summary>
        IReadOnlyList<string> ExtractEntities(string userPrompt, string rawSchemaJson);
    }

    // ═════════════════════════════════════════════════════════════════
    // 4. SQL VALIDATOR - Check generated SQL before execution
    // ═════════════════════════════════════════════════════════════════
    public interface ISqlValidator
    {
        /// <summary>
        /// Validate SQL against schema
        /// </summary>
        ValidationResult ValidateAgainstSchema(string sql, string rawSchemaJson);

        /// <summary>
        /// Check for SQL injection risks
        /// </summary>
        SecurityCheckResult CheckSecurity(string sql);

        /// <summary>
        /// Check for dangerous operations
        /// </summary>
        DangerCheckResult CheckForDangers(string sql);

        /// <summary>
        /// Clean and sanitize SQL
        /// </summary>
        string Sanitize(string sql);

        /// <summary>
        /// Suggest corrections for invalid SQL
        /// </summary>
        string? SuggestCorrection(string sql, ValidationResult validation);
    }

    // ═════════════════════════════════════════════════════════════════
    // 5. AI ORCHESTRATOR - High-level coordination
    // ═════════════════════════════════════════════════════════════════
    public interface IAiOrchestrator
    {
        /// <summary>
        /// Full pipeline: Schema → Prompt → SQL → Validation
        /// </summary>
        Task<AiOrchestrationResult> ProcessAsync(
            string rawSchemaJson,
            string userPrompt,
            OrchestrationOptions? options = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Quick generation without validation
        /// </summary>
        Task<string> QuickGenerateAsync(
            string rawSchemaJson,
            string userPrompt,
            CancellationToken cancellationToken = default);
    }
}
