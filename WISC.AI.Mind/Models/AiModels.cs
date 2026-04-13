using System;
using System.Collections.Generic;
using System.Text.Json;

namespace WISC.AI.Mind
{
    /// <summary>
    /// SQL Generation Result
    /// </summary>
    public class SqlGenerationResult
    {
        public bool Success { get; set; }
        public string GeneratedSql { get; set; } = "";
        public string? Explanation { get; set; }
        public string DetectedIntent { get; set; } = "";
        public string DetectedLanguage { get; set; } = "";
        public IReadOnlyList<string> ReferencedTables { get; set; } = Array.Empty<string>();
        public long ProcessingTimeMs { get; set; }
        public string? ErrorMessage { get; set; }
        public bool WasAmbiguous { get; set; }
        public string? FallbackMessage { get; set; }
        public ValidationResult? Validation { get; set; }
        public int EstimatedTokenUsage { get; set; }

        /// <summary>
        /// Check if SQL is clean and ready for Security module
        /// </summary>
        public bool IsCleanForSecurity => 
            Success && 
            !string.IsNullOrWhiteSpace(GeneratedSql) &&
            Validation?.IsValid == true;
    }

    /// <summary>
    /// AI Orchestration Result
    /// </summary>
    public class AiOrchestrationResult
    {
        public bool Success { get; set; }
        public string FinalSql { get; set; } = "";
        public string OriginalPrompt { get; set; } = "";
        public string DetectedLanguage { get; set; } = "";
        public IReadOnlyList<OrchestrationStep> Steps { get; set; } = Array.Empty<OrchestrationStep>();
        public long TotalTimeMs { get; set; }
        public string? ErrorMessage { get; set; };
        public bool UsedFallback { get; set; }
        public string? FallbackMessage { get; set; }
    }

    /// <summary>
    /// Orchestration Step
    /// </summary>
    public class OrchestrationStep
    {
        public string StepName { get; set; } = "";
        public bool Success { get; set; }
        public long DurationMs { get; set; }
        public string? Output { get; set; }
        public string? Error { get; set; }
    }

    /// <summary>
    /// Database Schema Model
    /// </summary>
    public class DatabaseSchema
    {
        public string DatabaseName { get; set; } = "";
        public DatabaseType Type { get; set; }
        public List<TableSchema> Tables { get; set; } = new();
        public List<RelationshipSchema> Relationships { get; set; } = new();
    }

    /// <summary>
    /// Table Schema
    /// </summary>
    public class TableSchema
    {
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public List<ColumnSchema> Columns { get; set; } = new();
        public List<string> PrimaryKeys { get; set; } = new();
    }

    /// <summary>
    /// Column Schema
    /// </summary>
    public class ColumnSchema
    {
        public string Name { get; set; } = "";
        public string DataType { get; set; } = "";
        public bool IsNullable { get; set; }
        public bool IsPrimaryKey { get; set; }
        public string? Description { get; set; }
    }

    /// <summary>
    /// Relationship Schema
    /// </summary>
    public class RelationshipSchema
    {
        public string FromTable { get; set; } = "";
        public string FromColumn { get; set; } = "";
        public string ToTable { get; set; } = "";
        public string ToColumn { get; set; } = "";
        public string Type { get; set; } = ""; // OneToMany, ManyToOne
    }

    /// <summary>
    /// Validation Result
    /// </summary>
    public class ValidationResult
    {
        public bool IsValid { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public List<TableReference> ReferencedTables { get; set; } = new();
    }

    /// <summary>
    /// Table Reference
    /// </summary>
    public class TableReference
    {
        public string TableName { get; set; } = "";
        public List<string> ReferencedColumns { get; set; } = new();
    }

    /// <summary>
    /// Security Check Result
    /// </summary>
    public class SecurityCheckResult
    {
        public bool IsSafe { get; set; }
        public List<string> DetectedRisks { get; set; } = new();
        public RiskLevel RiskLevel { get; set; }
        public List<string> SanitizationApplied { get; set; } = new();
    }

    /// <summary>
    /// Danger Check Result
    /// </summary>
    public class DangerCheckResult
    {
        public bool HasDangerousOperations { get; set; }
        public List<string> DetectedRisks { get; set; } = new();
        public RiskLevel Level { get; set; }
        public bool RequiresConfirmation { get; set; }
    }

    /// <summary>
    /// Schema Validation Result
    /// </summary>
    public class SchemaValidationResult
    {
        public bool IsValid { get; set; }
        public List<string> Errors { get; set; } = new();
        public int TableCount { get; set; }
        public int ColumnCount { get; set; }
    }

    /// <summary>
    /// Prompt Context
    /// </summary>
    public class PromptContext
    {
        public DatabaseType DatabaseType { get; set; }
        public string Language { get; set; } = "ar";
        public IReadOnlyList<string> PreferredTableAliases { get; set; } = Array.Empty<string>();
        public bool UseArabicProcessing { get; set; } = true;
    }

    /// <summary>
    /// Generation Options
    /// </summary>
    public class GenerationOptions
    {
        public DatabaseType DatabaseType { get; set; } = DatabaseType.SqlServer;
        public string Language { get; set; } = "ar";
        public int MaxTokens { get; set; } = KhaledAiDefaults.DefaultMaxTokens;
        public float Temperature { get; set; } = KhaledAiDefaults.DefaultTemperature;
        public bool ValidateOutput { get; set; } = true;
        public bool AllowSubqueries { get; set; } = true;
    }

    /// <summary>
    /// Orchestration Options
    /// </summary>
    public class OrchestrationOptions
    {
        public bool SkipValidation { get; set; } = false;
        public bool SkipSecurityCheck { get; set; } = false;
        public bool UseCache { get; set; } = true;
        public int TimeoutSeconds { get; set; } = KhaledAiDefaults.DefaultTimeoutSeconds;
    }

    public enum DatabaseType { SqlServer, PostgreSql, MySql, Oracle, Sqlite }
    public enum RiskLevel { None, Low, Medium, High, Critical }
}
