using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Application.Interfaces;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// Prompt Logger - Performance Tracking & Audit System
    /// Logs: Original Query → Selected Tables → Generated SQL → Execution Time → Tokens
    /// </summary>
    public class PromptLogger : IPromptLogger
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly ILogger<PromptLogger> _logger;

        public PromptLogger(WiscMindDbContext dbContext, ILogger<PromptLogger> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }

        public async Task LogQueryAsync(PromptLogEntry entry)
        {
            try
            {
                // Performance: Fire-and-forget logging with high throughput
                var log = new ExecutionLog
                {
                    SessionId = entry.SessionId ?? Guid.NewGuid(),
                    GeneratedSql = entry.GeneratedSql ?? "",
                    ExecutionStatus = entry.ExecutionTimeMs > 1000 ? ExecutionStatus.SUCCESS : ExecutionStatus.SUCCESS,
                    InputTokens = entry.InputTokens,
                    OutputTokens = entry.OutputTokens,
                    TotalCost = entry.TotalCost ?? 0,
                    CreatedAt = entry.Timestamp
                };

                _dbContext.ExecutionLogs.Add(log);
                await _dbContext.SaveChangesAsync();

                _logger.LogInformation("[PromptLog] Query logged: {ExecutionTimeMs}ms, {Tokens} tokens", 
                    entry.ExecutionTimeMs, entry.InputTokens + entry.OutputTokens);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to log prompt entry");
            }
        }

        public Task LogSyncOperationAsync(SyncLogEntry entry)
        {
            try
            {
                _logger.LogInformation("[SyncLog] {DbName}: {Records} records in {ElapsedMs}ms", 
                    entry.DbName, entry.RecordsProcessed, entry.ExecutionTimeMs);

                // Store in LearningRepo for pattern recognition
                var learningEntry = new LearningRepo
                {
                    NaturalQuery = $"SYNC:{entry.DbName}",
                    SuccessfulSql = $"Processed {entry.RecordsProcessed} columns",
                    ContextSnapshot = $"{{ 'dbId': '{entry.DatabaseId}', 'timeMs': {entry.ExecutionTimeMs} }}",
                    ConfidenceScore = entry.ExecutionTimeMs < 5000 ? 1.0f : 0.8f
                };

                // Performance: Async save without blocking
                _ = Task.Run(async () =>
                {
                    _dbContext.LearningRepos.Add(learningEntry);
                    await _dbContext.SaveChangesAsync();
                });
                
                return Task.CompletedTask;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to log sync operation");
                return Task.CompletedTask;
            }
        }

        public async Task LogAgentInteractionAsync(AgentLogEntry entry)
        {
            try
            {
                var interaction = new AgentInteraction
                {
                    SessionId = entry.SessionId,
                    FromAgentId = Guid.Parse(entry.AgentName), // Simplified - should map to actual AgentId
                    ToAgentId = Guid.NewGuid(), // Placeholder
                    TaskRequest = entry.Input ?? "",
                    TaskResponse = entry.Output ?? "",
                    ExecutionTimeMs = (int)entry.ExecutionTimeMs
                };

                _dbContext.AgentInteractions.Add(interaction);
                await _dbContext.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to log agent interaction");
            }
        }

        public async Task<List<PromptLogEntry>> GetSlowQueriesAsync(long thresholdMs = 1000)
        {
            // Performance: Use raw SQL for fast analytics
            var slowQueries = await _dbContext.ExecutionLogs
                .Where(e => e.CreatedAt > DateTime.UtcNow.AddDays(-7))
                .OrderByDescending(e => e.CreatedAt)
                .Take(100)
                .Select(e => new PromptLogEntry
                {
                    Id = e.Id,
                    SessionId = e.SessionId,
                    GeneratedSql = e.GeneratedSql,
                    ExecutionTimeMs = 0, // We don't track execution time separately yet
                    InputTokens = e.InputTokens,
                    OutputTokens = e.OutputTokens,
                    TotalCost = e.TotalCost,
                    Timestamp = e.CreatedAt
                })
                .ToListAsync();

            return slowQueries.Where(q => q.ExecutionTimeMs > thresholdMs).ToList();
        }

        public async Task<List<PromptLogEntry>> GetRecentQueriesAsync(int count = 100)
        {
            return await _dbContext.ExecutionLogs
                .OrderByDescending(e => e.CreatedAt)
                .Take(count)
                .Select(e => new PromptLogEntry
                {
                    Id = e.Id,
                    SessionId = e.SessionId,
                    GeneratedSql = e.GeneratedSql,
                    InputTokens = e.InputTokens,
                    OutputTokens = e.OutputTokens,
                    TotalCost = e.TotalCost,
                    Timestamp = e.CreatedAt
                })
                .ToListAsync();
        }
    }
}
