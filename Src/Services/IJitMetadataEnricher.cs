using Wisc.Mind.Domain.Entities;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// Result of JIT (Just-in-Time) metadata enrichment
    /// </summary>
    public class JitEnrichmentResult
    {
        public int TablesEnriched { get; set; }
        public int TablesFailed { get; set; }
        public List<string> EnrichedTableNames { get; set; } = new();
        public List<string> FailedTableNames { get; set; } = new();
        public long DurationMs { get; set; }
        public bool Success => TablesEnriched > 0 && TablesFailed == 0;
    }

    /// <summary>
    /// Just-in-Time Metadata Enricher - Fast, synchronous enrichment for 1-3 tables
    /// Uses Groq for speed, with strict rate limiting protection
    /// </summary>
    public interface IJitMetadataEnricher
    {
        /// <summary>
        /// Quickly enrich 1-3 tables that lack descriptions
        /// </summary>
        /// <param name="tablesToEnrich">Tables needing enrichment (max 3)</param>
        /// <param name="allDatabaseTables">All tables for global context</param>
        /// <param name="databaseDescription">Database description for context</param>
        /// <returns>JIT enrichment results</returns>
        Task<JitEnrichmentResult> EnrichTablesAsync(
            List<DatabaseTable> tablesToEnrich,
            List<DatabaseTable> allDatabaseTables,
            string? databaseDescription);

        /// <summary>
        /// Check if a table is eligible for JIT enrichment
        /// </summary>
        bool IsEligibleForJitEnrichment(DatabaseTable table);
    }
}
