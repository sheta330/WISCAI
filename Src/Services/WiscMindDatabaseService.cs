using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Wisc.Mind.Application.Interfaces;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// WISC Mind Database Service - Implementation of IWiscMindDatabase
    /// Standalone service for external project usage
    /// </summary>
    public class WiscMindDatabaseService : IWiscMindDatabase
    {
        private readonly WiscMindDbContext _context;

        public WiscMindDatabaseService(WiscMindDbContext context)
        {
            _context = context;
        }

        #region Schema Operations

        public async Task<List<DatabasesRegistry>> GetDatabasesAsync()
        {
            return await _context.DatabasesRegistry
                .AsNoTracking()
                .ToListAsync();
        }

        public async Task<DatabasesRegistry?> GetDatabaseAsync(Guid id)
        {
            return await _context.DatabasesRegistry
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == id);
        }

        public async Task<List<DatabaseTable>> GetTablesAsync(Guid databaseId)
        {
            return await _context.DatabaseTables
                .Where(t => t.DatabaseId == databaseId)
                .AsNoTracking()
                .ToListAsync();
        }

        public async Task<List<TableColumn>> GetColumnsAsync(Guid tableId)
        {
            return await _context.TableColumns
                .Where(c => c.TableId == tableId)
                .AsNoTracking()
                .ToListAsync();
        }

        public async Task<List<TableRelationship>> GetRelationshipsAsync(Guid tableId)
        {
            return await _context.TableRelationships
                .Where(r => r.SourceTableId == tableId || r.TargetTableId == tableId)
                .AsNoTracking()
                .ToListAsync();
        }

        #endregion

        #region Agent Operations

        public async Task<List<AgentPrompt>> GetActiveAgentsAsync()
        {
            return await _context.AgentPrompts
                .Where(a => a.IsActive)
                .OrderBy(a => a.ExecutionOrder)
                .AsNoTracking()
                .ToListAsync();
        }

        public async Task<AgentPrompt?> GetAgentAsync(string agentName)
        {
            return await _context.AgentPrompts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.AgentName == agentName && a.IsActive);
        }

        public async Task<AgentPrompt?> GetMasterRouterAsync()
        {
            return await GetAgentAsync("MASTER_ROUTER");
        }

        #endregion

        #region Semantic Search

        public async Task<List<SemanticSearchIndex>> SearchSemanticAsync(string query, string targetType)
        {
            // Parse targetType string to enum
            if (!Enum.TryParse<SemanticTargetType>(targetType, out var targetTypeEnum))
            {
                return new List<SemanticSearchIndex>();
            }

            // Simple keyword search (in production: use vector search)
            return await _context.SemanticSearchIndices
                .Where(s => s.TargetType == targetTypeEnum && 
                           (s.Keywords.Contains(query) || s.Synonyms.Contains(query)))
                .AsNoTracking()
                .ToListAsync();
        }

        #endregion

        #region Session Management

        public async Task<AiSession> CreateSessionAsync(AiSession session)
        {
            _context.AiSessions.Add(session);
            await _context.SaveChangesAsync();
            return session;
        }

        public async Task<AiSession?> GetSessionAsync(Guid sessionId)
        {
            return await _context.AiSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.SessionId == sessionId);
        }

        public async Task UpdateSessionAsync(AiSession session)
        {
            _context.AiSessions.Update(session);
            await _context.SaveChangesAsync();
        }

        #endregion

        #region Logging

        public async Task LogExecutionAsync(ExecutionLog log)
        {
            _context.ExecutionLogs.Add(log);
            await _context.SaveChangesAsync();
        }

        public async Task<List<ExecutionLog>> GetSlowQueriesAsync(long thresholdMs)
        {
            // Note: This is a simplified version
            // In production, would filter by execution time stored in DB
            return await _context.ExecutionLogs
                .Where(e => e.ExecutionStatus == ExecutionStatus.SUCCESS)
                .OrderByDescending(e => e.CreatedAt)
                .Take(100)
                .AsNoTracking()
                .ToListAsync();
        }

        #endregion

        #region Learning

        public async Task<LearningRepo?> FindSimilarQueryAsync(string naturalQuery)
        {
            // Simple exact match (in production: use vector similarity)
            return await _context.LearningRepos
                .Where(l => l.NaturalQuery == naturalQuery)
                .OrderByDescending(l => l.ConfidenceScore)
                .AsNoTracking()
                .FirstOrDefaultAsync();
        }

        public async Task SaveLearningAsync(LearningRepo learning)
        {
            _context.LearningRepos.Add(learning);
            await _context.SaveChangesAsync();
        }

        #endregion
    }
}
