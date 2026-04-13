using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Wisc.Mind.Application.Interfaces
{
    /// <summary>
    /// Prompt Logger Interface - Performance-First Logging Strategy
    /// Logs: Original Query, Selected Tables, Generated SQL, Execution Time, Tokens
    /// </summary>
    public interface IPromptLogger
    {
        Task LogQueryAsync(PromptLogEntry entry);
        Task LogSyncOperationAsync(SyncLogEntry entry);
        Task LogAgentInteractionAsync(AgentLogEntry entry);
        Task<List<PromptLogEntry>> GetSlowQueriesAsync(long thresholdMs = 1000);
        Task<List<PromptLogEntry>> GetRecentQueriesAsync(int count = 100);
    }

    public class PromptLogEntry
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid? SessionId { get; set; }
        public string OriginalQuestion { get; set; } = string.Empty;
        public string? SelectedTables { get; set; } // JSON array
        public string? GeneratedSql { get; set; }
        public long ExecutionTimeMs { get; set; }
        public int InputTokens { get; set; }
        public int OutputTokens { get; set; }
        public decimal? TotalCost { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public class AgentLogEntry
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid SessionId { get; set; }
        public string AgentName { get; set; } = string.Empty;
        public string TaskType { get; set; } = string.Empty;
        public string? Input { get; set; }
        public string? Output { get; set; }
        public long ExecutionTimeMs { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public class SyncLogEntry
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid DatabaseId { get; set; }
        public string DbName { get; set; } = "";
        public int RecordsProcessed { get; set; }
        public long ExecutionTimeMs { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}
