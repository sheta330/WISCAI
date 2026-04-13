using Wisc.Mind.Domain.Entities;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// Enrichment result containing bilingual descriptions
    /// </summary>
    public class EnrichmentResult
    {
        public string EnglishDescription { get; set; } = string.Empty;
        public string ArabicDescription { get; set; } = string.Empty;
        public string Reasoning { get; set; } = string.Empty;
        public double ConfidenceScore { get; set; }
    }

    /// <summary>
    /// Statistics from an enrichment run
    /// </summary>
    public class EnrichmentStatistics
    {
        public int TablesEnriched { get; set; }
        public int ColumnsEnriched { get; set; }
        public int TablesSkipped { get; set; }
        public int ColumnsSkipped { get; set; }
        public int RelationshipsAnalyzed { get; set; }
        public List<string> Insights { get; set; } = new();
        public TimeSpan Duration { get; set; }
    }

    /// <summary>
    /// Adaptive Metadata Enricher with Self-Correction capabilities
    /// Intelligently populates and updates table/column descriptions using AI context
    /// </summary>
    public interface IAdaptiveMetadataEnricher
    {
        /// <summary>
        /// Performs initial enrichment for all tables and columns with missing descriptions
        /// </summary>
        /// <param name="databaseId">Target database ID</param>
        /// <param name="forceReEnrich">If true, also re-enrich AI-generated descriptions</param>
        /// <returns>Statistics about the enrichment process</returns>
        Task<EnrichmentStatistics> EnrichDatabaseAsync(Guid databaseId, bool forceReEnrich = false);

        /// <summary>
        /// Analyzes relationships and updates descriptions based on new insights (Self-Correction)
        /// </summary>
        /// <param name="databaseId">Target database ID</param>
        /// <returns>Statistics about the self-correction process</returns>
        Task<EnrichmentStatistics> SelfCorrectAsync(Guid databaseId);

        /// <summary>
        /// Generates descriptions for a specific table with full context awareness
        /// </summary>
        Task<EnrichmentResult?> EnrichTableAsync(
            Guid databaseId,
            DatabaseTable table,
            List<DatabaseTable> allTables,
            List<TableRelationship> relationships,
            string? databaseDescription);

        /// <summary>
        /// Generates descriptions for a specific column with table context
        /// </summary>
        Task<EnrichmentResult?> EnrichColumnAsync(
            TableColumn column,
            DatabaseTable table,
            List<TableColumn> allColumnsInTable,
            string? databaseDescription);

        /// <summary>
        /// Checks if a description should be enriched (empty or AI-generated)
        /// </summary>
        bool ShouldEnrich(string? currentDescription, DescriptionSource source);

        /// <summary>
        /// Gets enrichment status for a database
        /// </summary>
        Task<EnrichmentStatus> GetEnrichmentStatusAsync(Guid databaseId);
    }

    /// <summary>
    /// Status of enrichment for a database
    /// </summary>
    public class EnrichmentStatus
    {
        public Guid DatabaseId { get; set; }
        public DateTime? LastEnrichedAt { get; set; }
        public int TotalTables { get; set; }
        public int EnrichedTables { get; set; }
        public int UserDefinedDescriptions { get; set; }
        public bool IsEnrichmentInProgress { get; set; }
        public List<string> PendingInsights { get; set; } = new();
    }
}
