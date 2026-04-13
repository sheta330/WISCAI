using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WISC.AI.Mind
{
    /// <summary>
    /// WISC.AI.Mind - Flexible AI Engine
    /// Generate SQL from schema + prompt without direct DB connection
    /// </summary>

    // ═════════════════════════════════════════════════════════════════
    // 1. SQL GENERATOR - From Raw Schema + Prompt
    // ═════════════════════════════════════════════════════════════════
    public interface ISqlGenerator
    {
        /// <summary>
        /// Generate SQL from raw schema string (NO DB CONNECTION NEEDED)
        /// </summary>
        Task<SqlGenerationResult> GenerateAsync(
            string rawSchemaJson,
            string userPrompt,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Generate with explicit database type hint
        /// </summary>
        Task<SqlGenerationResult> GenerateAsync(
            string rawSchemaJson,
            string userPrompt,
            DatabaseType databaseType,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Generate with context/history
        /// </summary>
        Task<SqlGenerationResult> GenerateWithContextAsync(
            string rawSchemaJson,
            string userPrompt,
            ConversationContext context,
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
        /// Convert structured schema to LLM-optimized format
        /// </summary>
        string FormatForLlm(IReadOnlyList<TableSchema> tables);

        /// <summary>
        /// Format with relationship hints
        /// </summary>
        string FormatWithRelationships(
            IReadOnlyList<TableSchema> tables,
            IReadOnlyList<RelationshipSchema> relationships);

        /// <summary>
        /// Minimal format (just table/column names)
        /// </summary>
        string FormatMinimal(IReadOnlyList<TableSchema> tables);

        /// <summary>
        /// Full format with all metadata
        /// </summary>
        string FormatComplete(DatabaseSchema databaseSchema);

        /// <summary>
        /// Format specific tables only
        /// </summary>
        string FormatSubset(IReadOnlyList<TableSchema> tables, IReadOnlyList<string> tableNames);
    }

    // ═════════════════════════════════════════════════════════════════
    // 3. PROMPT ENGINEER - Optimize prompts for better SQL
    // ═════════════════════════════════════════════════════════════════
    public interface IPromptEngineer
    {
        /// <summary>
        /// Enhance user prompt with context
        /// </summary>
        string Enhance(string userPrompt, PromptContext context);

        /// <summary>
        /// Build few-shot examples into prompt
        /// </summary>
        string BuildFewShot(string userPrompt, IReadOnlyList<ExampleQuery> examples);

        /// <summary>
        /// Add safety constraints to prompt
        /// </summary>
        string AddSafetyConstraints(string prompt);

        /// <summary>
        /// Detect intent from user prompt
        /// </summary>
        DetectedIntent DetectIntent(string userPrompt);

        /// <summary>
        /// Extract mentioned entities (tables, columns) from prompt
        /// </summary>
        IReadOnlyList<string> ExtractEntities(string userPrompt);
    }

    // ═════════════════════════════════════════════════════════════════
    // 4. SQL VALIDATOR - Check generated SQL before execution
    // ═════════════════════════════════════════════════════════════════
    public interface ISqlValidator
    {
        /// <summary>
        /// Validate against schema
        /// </summary>
        ValidationResult ValidateAgainstSchema(string sql, string rawSchemaJson);

        /// <summary>
        /// Check for dangerous operations
        /// </summary>
        DangerCheckResult CheckForDangers(string sql);

        /// <summary>
        /// Validate with specific rules
        /// </summary>
        ValidationResult ValidateWithRules(string sql, ValidationRules rules);

        /// <summary>
        /// Suggest corrections for invalid SQL
        /// </summary>
        string? SuggestCorrection(string sql, ValidationResult validation);
    }

    // ═════════════════════════════════════════════════════════════════
    // 5. CONVERSATION MANAGER - Multi-turn dialogue
    // ═════════════════════════════════════════════════════════════════
    public interface IConversationManager
    {
        /// <summary>
        /// Start new conversation
        /// </summary>
        ConversationContext StartConversation(string rawSchemaJson);

        /// <summary>
        /// Add exchange to context
        /// </summary>
        void AddExchange(ConversationContext context, string userPrompt, string generatedSql);

        /// <summary>
        /// Build context-aware prompt
        /// </summary>
        string BuildContextualPrompt(ConversationContext context, string newUserPrompt);

        /// <summary>
        /// Summarize conversation for token limit
        /// </summary>
        ConversationContext Compress(ConversationContext context, int maxTokens);
    }

    // ═════════════════════════════════════════════════════════════════
    // DATA MODELS
    // ═════════════════════════════════════════════════════════════════
    public class SqlGenerationResult
    {
        public bool Success { get; set; }
        public string GeneratedSql { get; set; } = "";
        public string? Explanation { get; set; }
        public string DetectedIntent { get; set; } = "";
        public IReadOnlyList<string> ReferencedTables { get; set; } = Array.Empty<string>();
        public long ProcessingTimeMs { get; set; }
        public string? ErrorMessage { get; set; }
        public ValidationResult? Validation { get; set; }
        public int EstimatedTokenUsage { get; set; }
    }

    public class DatabaseSchema
    {
        public string DatabaseName { get; set; } = "";
        public DatabaseType Type { get; set; }
        public IReadOnlyList<TableSchema> Tables { get; set; } = Array.Empty<TableSchema>();
        public IReadOnlyList<RelationshipSchema> Relationships { get; set; } = Array.Empty<RelationshipSchema>();
    }

    public class TableSchema
    {
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public IReadOnlyList<ColumnSchema> Columns { get; set; } = Array.Empty<ColumnSchema>();
        public IReadOnlyList<string> PrimaryKeys { get; set; } = Array.Empty<string>();
        public IReadOnlyList<IndexSchema> Indexes { get; set; } = Array.Empty<IndexSchema>();
    }

    public class ColumnSchema
    {
        public string Name { get; set; } = "";
        public string DataType { get; set; } = "";
        public bool IsNullable { get; set; }
        public bool IsPrimaryKey { get; set; }
        public bool IsForeignKey { get; set; }
        public string? Description { get; set; }
        public object? DefaultValue { get; set; }
    }

    public class RelationshipSchema
    {
        public string FromTable { get; set; } = "";
        public string FromColumn { get; set; } = "";
        public string ToTable { get; set; } = "";
        public string ToColumn { get; set; } = "";
        public string RelationshipType { get; set; } = ""; // OneToMany, ManyToOne, etc.
    }

    public class IndexSchema
    {
        public string Name { get; set; } = "";
        public IReadOnlyList<string> Columns { get; set; } = Array.Empty<string>();
        public bool IsUnique { get; set; }
    }

    public class ConversationContext
    {
        public Guid ConversationId { get; set; } = Guid.NewGuid();
        public string RawSchemaJson { get; set; } = "";
        public IReadOnlyList<ConversationExchange> Exchanges { get; set; } = Array.Empty<ConversationExchange>();
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class ConversationExchange
    {
        public string UserPrompt { get; set; } = "";
        public string GeneratedSql { get; set; } = "";
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public class DetectedIntent
    {
        public string PrimaryIntent { get; set; } = ""; // READ, WRITE, AGGREGATE, etc.
        public IReadOnlyList<string> SecondaryIntents { get; set; } = Array.Empty<string>();
        public double Confidence { get; set; }
    }

    public class ValidationResult
    {
        public bool IsValid { get; set; }
        public IReadOnlyList<string> Errors { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();
    }

    public class DangerCheckResult
    {
        public bool HasDangerousOperations { get; set; }
        public IReadOnlyList<string> DetectedRisks { get; set; } = Array.Empty<string>();
        public RiskLevel Level { get; set; }
    }

    public class ValidationRules
    {
        public bool ForbidDeleteWithoutWhere { get; set; } = true;
        public bool ForbidUpdateWithoutWhere { get; set; } = true;
        public bool ForbidDropTable { get; set; } = true;
        public bool ForbidTruncate { get; set; } = true;
        public bool RequireTableValidation { get; set; } = true;
    }

    public class PromptContext
    {
        public DatabaseType DatabaseType { get; set; }
        public IReadOnlyList<string> PreferredTableAliases { get; set; } = Array.Empty<string>();
        public string? TimeZone { get; set; }
        public bool UseCtePreferentially { get; set; }
    }

    public class ExampleQuery
    {
        public string NaturalLanguage { get; set; } = "";
        public string Sql { get; set; } = "";
        public string? Explanation { get; set; }
    }

    public enum DatabaseType { SqlServer, PostgreSql, MySql, Oracle, Sqlite }
    public enum RiskLevel { None, Low, Medium, High, Critical }
}
