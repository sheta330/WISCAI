using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Wisc.Mind.DynamicAgents.LLM
{
    /// <summary>
    /// Provides dynamic intent context based on database metadata and business rules
    /// Task 3: Dynamic Intent Mapping - Adapts understanding based on connected database
    /// </summary>
    public interface IIntentContextProvider
    {
        /// <summary>
        /// Get available business actions/intents for a specific database
        /// These are fetched from BusinessRules table and drive the intent classifier
        /// </summary>
        /// <param name="databaseId">The target database</param>
        /// <returns>List of available intents with descriptions</returns>
        Task<IReadOnlyList<AvailableIntent>> GetAvailableIntentsAsync(Guid databaseId);

        /// <summary>
        /// Get the database schema context (table names) to include in intent classification
        /// </summary>
        /// <param name="databaseId">The target database</param>
        /// <returns>Schema context with table names</returns>
        Task<DatabaseSchemaContext> GetSchemaContextAsync(Guid databaseId);

        /// <summary>
        /// Build a complete dynamic system prompt for the intent classifier
        /// </summary>
        /// <param name="databaseId">The target database</param>
        /// <returns>Dynamic system prompt string</returns>
        Task<string> BuildDynamicSystemPromptAsync(Guid databaseId);
    }

    /// <summary>
    /// Represents an available intent/action for a database
    /// </summary>
    public class AvailableIntent
    {
        /// <summary>
        /// Intent name (e.g., "SALE", "INVENTORY_QUERY", "PATIENT_ADMISSION")
        /// </summary>
        public string IntentName { get; set; } = string.Empty;

        /// <summary>
        /// Human-readable description of what this intent does
        /// </summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// Example queries that would trigger this intent
        /// </summary>
        public List<string> ExampleQueries { get; set; } = new();

        /// <summary>
        /// Tables typically involved in this intent
        /// </summary>
        public List<string> RelatedTables { get; set; } = new();

        /// <summary>
        /// Whether this intent requires write operations
        /// </summary>
        public bool RequiresWrite { get; set; }

        /// <summary>
        /// Complexity level: simple, moderate, complex
        /// </summary>
        public string Complexity { get; set; } = "simple";
    }

    /// <summary>
    /// Database schema context for intent classification
    /// </summary>
    public class DatabaseSchemaContext
    {
        /// <summary>
        /// Database identifier
        /// </summary>
        public Guid DatabaseId { get; set; }

        /// <summary>
        /// Database name
        /// </summary>
        public string DatabaseName { get; set; } = string.Empty;

        /// <summary>
        /// Available table names in the database
        /// </summary>
        public List<string> TableNames { get; set; } = new();

        /// <summary>
        /// Domain hint if available (healthcare, retail, manufacturing, etc.)
        /// </summary>
        public string? DomainHint { get; set; }
    }
}
