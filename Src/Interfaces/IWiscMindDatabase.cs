using System.Collections.Generic;
using System.Threading.Tasks;
using Wisc.Mind.Domain.Entities;

namespace Wisc.Mind.Application.Interfaces
{
    /// <summary>
    /// WISC Mind Database Interface - For external project usage
    /// Standalone, reusable interface for WISC AI operations
    /// </summary>
    public interface IWiscMindDatabase
    {
        // Schema Operations
        Task<List<DatabasesRegistry>> GetDatabasesAsync();
        Task<DatabasesRegistry?> GetDatabaseAsync(System.Guid id);
        Task<List<DatabaseTable>> GetTablesAsync(System.Guid databaseId);
        Task<List<TableColumn>> GetColumnsAsync(System.Guid tableId);
        Task<List<TableRelationship>> GetRelationshipsAsync(System.Guid tableId);

        // Agent Operations
        Task<List<AgentPrompt>> GetActiveAgentsAsync();
        Task<AgentPrompt?> GetAgentAsync(string agentName);
        Task<AgentPrompt?> GetMasterRouterAsync();

        // Semantic Search
        Task<List<SemanticSearchIndex>> SearchSemanticAsync(string query, string targetType);

        // Session Management
        Task<AiSession> CreateSessionAsync(AiSession session);
        Task<AiSession?> GetSessionAsync(System.Guid sessionId);
        Task UpdateSessionAsync(AiSession session);

        // Logging
        Task LogExecutionAsync(ExecutionLog log);
        Task<List<ExecutionLog>> GetSlowQueriesAsync(long thresholdMs);

        // Learning
        Task<LearningRepo?> FindSimilarQueryAsync(string naturalQuery);
        Task SaveLearningAsync(LearningRepo learning);
    }
}
