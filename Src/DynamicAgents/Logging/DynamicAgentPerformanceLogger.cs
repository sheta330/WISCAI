using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Application.Interfaces;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.DynamicAgents.Core;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.DynamicAgents.Logging
{
    /// <summary>
    /// مسجل أداء الوكلاء الديناميكية - يتتبع الدقة والأداء
    /// </summary>
    public class DynamicAgentPerformanceLogger
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly IPromptLogger _promptLogger;
        private readonly ILogger<DynamicAgentPerformanceLogger> _logger;

        public DynamicAgentPerformanceLogger(
            WiscMindDbContext dbContext,
            IPromptLogger promptLogger,
            ILogger<DynamicAgentPerformanceLogger> logger)
        {
            _dbContext = dbContext;
            _promptLogger = promptLogger;
            _logger = logger;
        }

        /// <summary>
        /// تسجيل أداء وكيل ديناميكي
        /// </summary>
        public async Task LogDynamicAgentExecutionAsync(DynamicAgentLogEntry entry)
        {
            try
            {
                // 1. تسجيل في ExecutionLogs الرئيسي
                var executionLog = new ExecutionLog
                {
                    SessionId = entry.SessionId,
                    GeneratedSql = entry.GeneratedSQL ?? "",
                    ExecutionStatus = entry.Success ? ExecutionStatus.SUCCESS : ExecutionStatus.FAILED,
                    ErrorMessage = entry.ErrorMessage,
                    InputTokens = entry.InputTokens,
                    OutputTokens = entry.OutputTokens,
                    TotalCost = (decimal)entry.EstimatedCost,
                    CreatedAt = DateTime.UtcNow,
                    IsAutoHealed = entry.WasCorrected
                };

                _dbContext.ExecutionLogs.Add(executionLog);

                // 2. تسجيل في LearningRepo للتحليل المستقبلي
                var learningEntry = new LearningRepo
                {
                    NaturalQuery = entry.UserSpeech,
                    SuccessfulSql = entry.Success ? JsonSerializer.Serialize(entry.OutputData) : "",
                    UsageCount = entry.Success ? 1 : 0,
                    ContextSnapshot = JsonSerializer.Serialize(new
                    {
                        AgentType = entry.AgentType,
                        IsDynamic = true,
                        Dependencies = entry.Dependencies,
                        SystemPromptLength = entry.SystemPromptLength,
                        LLMResponseTime = entry.LLMResponseTimeMs
                    }),
                    ConfidenceScore = (float)entry.ConfidenceScore,
                    CreatedAt = DateTime.UtcNow
                };

                _dbContext.LearningRepos.Add(learningEntry);

                // 3. تسجيل تفاصيل إضافية للوكلاء الديناميكية
                if (entry.IsDynamic)
                {
                    await LogDynamicAgentSpecificMetricsAsync(entry);
                    await _dbContext.SaveChangesAsync();
                }
                else
                {
                    await _dbContext.SaveChangesAsync();
                }


                _logger.LogInformation(
                    "[DynamicAgentLog] {AgentType} | Success: {Success} | Time: {ResponseTime}ms | Confidence: {Confidence:P}",
                    entry.AgentType, entry.Success, entry.LLMResponseTimeMs, entry.ConfidenceScore);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to log dynamic agent execution");
            }
        }

        /// <summary>
        /// تسجيل مؤشرات أداء خاصة بالوكلاء الديناميكية
        /// </summary>
        private async Task LogDynamicAgentSpecificMetricsAsync(DynamicAgentLogEntry entry)
        {
            // Create a specialized log entry for dynamic agents comparison
            var dynamicMetrics = new AgentPrompt
            {
                AgentName = $"dynamic_{entry.AgentType}",
                Version = 1,
                SystemPrompt = entry.SystemPromptPreview ?? "",
                ModelConfig = JsonSerializer.Serialize(new
                {
                    IsDynamic = true,
                    Dependencies = entry.Dependencies,
                    SemanticProfileUsed = entry.SemanticProfileData?.DiscoveredTables?.Count ?? 0,
                    LLMModel = entry.LLMModel ?? "unknown",
                    Temperature = entry.Temperature,
                    MaxTokens = entry.MaxTokens
                }),
                IsActive = entry.Success // Only mark as production if it succeeded
            };

            _dbContext.AgentPrompts.Add(dynamicMetrics);
            await Task.CompletedTask;
        }

        /// <summary>
        /// مقارنة أداء الوكلاء الديناميكية vs الثابتة
        /// </summary>
        public async Task<AgentPerformanceComparison> ComparePerformanceAsync(string agentType, int days = 30)
        {
            var fromDate = DateTime.UtcNow.AddDays(-days);

            var dynamicLogs = await _dbContext.LearningRepos
                .Where(l => l.CreatedAt >= fromDate && 
                           l.ContextSnapshot.Contains($"\"AgentType\":\"{agentType}\"") &&
                           l.ContextSnapshot.Contains("\"IsDynamic\":true"))
                .ToListAsync();

            var staticLogs = await _dbContext.LearningRepos
                .Where(l => l.CreatedAt >= fromDate && 
                           l.ContextSnapshot.Contains($"\"AgentType\":\"{agentType}\"") &&
                           !l.ContextSnapshot.Contains("\"IsDynamic\":true"))
                .ToListAsync();

            var comparison = new AgentPerformanceComparison
            {
                AgentType = agentType,
                PeriodDays = days,
                
                DynamicStats = new PerformanceStats
                {
                    TotalExecutions = dynamicLogs.Count,
                    SuccessfulExecutions = dynamicLogs.Count(l => l.UsageCount > 0),
                    FailedExecutions = dynamicLogs.Count(l => l.UsageCount == 0),
                    AverageConfidence = dynamicLogs.Any() ? dynamicLogs.Average(l => l.ConfidenceScore) : 0,
                    AverageResponseTime = ExtractAverageResponseTime(dynamicLogs)
                },
                
                StaticStats = new PerformanceStats
                {
                    TotalExecutions = staticLogs.Count,
                    SuccessfulExecutions = staticLogs.Count(l => l.UsageCount > 0),
                    FailedExecutions = staticLogs.Count(l => l.UsageCount == 0),
                    AverageConfidence = staticLogs.Any() ? staticLogs.Average(l => l.ConfidenceScore) : 0,
                    AverageResponseTime = ExtractAverageResponseTime(staticLogs)
                }
            };

            // Calculate accuracy rates
            comparison.DynamicStats.AccuracyRate = comparison.DynamicStats.TotalExecutions > 0
                ? (double)comparison.DynamicStats.SuccessfulExecutions / comparison.DynamicStats.TotalExecutions
                : 0;

            comparison.StaticStats.AccuracyRate = comparison.StaticStats.TotalExecutions > 0
                ? (double)comparison.StaticStats.SuccessfulExecutions / comparison.StaticStats.TotalExecutions
                : 0;

            return comparison;
        }

        private double ExtractAverageResponseTime(List<LearningRepo> logs)
        {
            var times = new List<double>();
            
            foreach (var log in logs)
            {
                try
                {
                    var context = JsonSerializer.Deserialize<JsonElement>(log.ContextSnapshot);
                    if (context.TryGetProperty("LLMResponseTime", out var timeElement))
                    {
                        times.Add(timeElement.GetDouble());
                    }
                }
                catch { }
            }

            return times.Any() ? times.Average() : 0;
        }

        /// <summary>
        /// طباعة تقرير مقارنة الأداء
        /// </summary>
        public void PrintPerformanceReport(AgentPerformanceComparison comparison)
        {
            Console.WriteLine("\n╔══════════════════════════════════════════════════════════════════╗");
            Console.WriteLine("║        📊 DYNAMIC vs STATIC AGENT PERFORMANCE REPORT             ║");
            Console.WriteLine($"║        Agent: {comparison.AgentType,-20} Period: {comparison.PeriodDays} days     ║");
            Console.WriteLine("╠══════════════════════════════════════════════════════════════════╣");
            
            // Dynamic Stats
            Console.WriteLine("║  🤖 DYNAMIC AGENT:");
            Console.WriteLine($"║     Executions:    {comparison.DynamicStats.TotalExecutions,5}");
            Console.WriteLine($"║     Success:       {comparison.DynamicStats.SuccessfulExecutions,5} ({comparison.DynamicStats.AccuracyRate:P1})");
            Console.WriteLine($"║     Failed:         {comparison.DynamicStats.FailedExecutions,5}");
            Console.WriteLine($"║     Avg Confidence: {comparison.DynamicStats.AverageConfidence,5:F2}");
            Console.WriteLine($"║     Avg Time:       {comparison.DynamicStats.AverageResponseTime,5:F0}ms");
            
            Console.WriteLine("║");
            
            // Static Stats
            Console.WriteLine("║  🔧 STATIC AGENT:");
            Console.WriteLine($"║     Executions:    {comparison.StaticStats.TotalExecutions,5}");
            Console.WriteLine($"║     Success:       {comparison.StaticStats.SuccessfulExecutions,5} ({comparison.StaticStats.AccuracyRate:P1})");
            Console.WriteLine($"║     Failed:         {comparison.StaticStats.FailedExecutions,5}");
            Console.WriteLine($"║     Avg Confidence: {comparison.StaticStats.AverageConfidence,5:F2}");
            Console.WriteLine($"║     Avg Time:       {comparison.StaticStats.AverageResponseTime,5:F0}ms");
            
            Console.WriteLine("╠══════════════════════════════════════════════════════════════════╣");
            
            // Comparison
            var diffAccuracy = comparison.DynamicStats.AccuracyRate - comparison.StaticStats.AccuracyRate;
            var diffTime = comparison.DynamicStats.AverageResponseTime - comparison.StaticStats.AverageResponseTime;
            
            Console.WriteLine("║  📈 COMPARISON:");
            Console.WriteLine($"║     Accuracy Diff:  {(diffAccuracy >= 0 ? "+" : "")}{diffAccuracy:P1} {(diffAccuracy >= 0 ? "👍" : "👎")}");
            Console.WriteLine($"║     Time Diff:      {(diffTime >= 0 ? "+" : "")}{diffTime:F0}ms {(diffTime <= 0 ? "👍" : "👎")}");
            
            // Recommendation
            Console.WriteLine("╠══════════════════════════════════════════════════════════════════╣");
            if (comparison.DynamicStats.AccuracyRate >= comparison.StaticStats.AccuracyRate - 0.05)
            {
                Console.WriteLine("║  ✅ RECOMMENDATION: Dynamic agent is PRODUCTION READY");
                Console.WriteLine("║     Accuracy is within 5% of static agent performance.");
            }
            else
            {
                Console.WriteLine("║  ⚠️  RECOMMENDATION: Dynamic agent needs IMPROVEMENT");
                Console.WriteLine("║     Accuracy is below static agent by > 5%.");
                Console.WriteLine("║     Suggested: Refine system prompt or add more examples.");
            }
            Console.WriteLine("╚══════════════════════════════════════════════════════════════════╝");
        }

        /// <summary>
        /// الحصول على إحصائيات الوكيل الديناميكي
        /// </summary>
        public async Task<DynamicAgentStatistics> GetDynamicAgentStatsAsync(string agentType, int days = 7)
        {
            var fromDate = DateTime.UtcNow.AddDays(-days);

            var logs = await _dbContext.LearningRepos
                .Where(l => l.CreatedAt >= fromDate && 
                           l.ContextSnapshot.Contains($"\"AgentType\":\"{agentType}\"") &&
                           l.ContextSnapshot.Contains("\"IsDynamic\":true"))
                .ToListAsync();

            return new DynamicAgentStatistics
            {
                AgentType = agentType,
                TotalExecutions = logs.Count,
                SuccessRate = logs.Any() ? (double)logs.Count(l => l.UsageCount > 0) / logs.Count : 0,
                AverageConfidence = logs.Any() ? logs.Average(l => l.ConfidenceScore) : 0,
                CommonErrors = logs
                    .Where(l => !string.IsNullOrEmpty(l.SuccessfulSql) && l.SuccessfulSql.StartsWith("error:"))
                    .GroupBy(l => l.SuccessfulSql)
                    .OrderByDescending(g => g.Count())
                    .Take(5)
                    .ToDictionary(g => g.Key, g => g.Count()),
                ImprovementTrend = CalculateImprovementTrend(logs)
            };
        }

        private string CalculateImprovementTrend(List<LearningRepo> logs)
        {
            if (logs.Count < 5) return "insufficient_data";

            var ordered = logs.OrderBy(l => l.CreatedAt).ToList();
            var firstHalf = ordered.Take(ordered.Count / 2).Average(l => l.ConfidenceScore);
            var secondHalf = ordered.Skip(ordered.Count / 2).Average(l => l.ConfidenceScore);

            if (secondHalf > firstHalf + 0.1) return "improving";
            if (secondHalf < firstHalf - 0.1) return "degrading";
            return "stable";
        }
    }

    /// <summary>
    /// مدخل سجل الوكيل الديناميكي
    /// </summary>
    public class DynamicAgentLogEntry
    {
        public Guid SessionId { get; set; }
        public string AgentType { get; set; }
        public string UserSpeech { get; set; }
        public bool IsDynamic { get; set; } = true;
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string GeneratedSQL { get; set; }
        public Dictionary<string, object> OutputData { get; set; }
        public List<string> Dependencies { get; set; }
        
        // LLM-specific
        public int InputTokens { get; set; }
        public int OutputTokens { get; set; }
        public double EstimatedCost { get; set; }
        public double LLMResponseTimeMs { get; set; }
        public string LLMModel { get; set; }
        public double Temperature { get; set; }
        public int MaxTokens { get; set; }
        
        // Prompt info
        public string SystemPromptPreview { get; set; }
        public int SystemPromptLength { get; set; }
        public int SemanticProfile { get; set; }
        public Semantic.AgentSemanticProfile SemanticProfileData { get; set; }
        
        // Performance
        public double ConfidenceScore { get; set; }
        public bool WasCorrected { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// مقارنة الأداء
    /// </summary>
    public class AgentPerformanceComparison
    {
        public string AgentType { get; set; }
        public int PeriodDays { get; set; }
        public PerformanceStats DynamicStats { get; set; } = new();
        public PerformanceStats StaticStats { get; set; } = new();
    }

    public class PerformanceStats
    {
        public int TotalExecutions { get; set; }
        public int SuccessfulExecutions { get; set; }
        public int FailedExecutions { get; set; }
        public double AccuracyRate { get; set; }
        public float AverageConfidence { get; set; }
        public double AverageResponseTime { get; set; }
    }

    /// <summary>
    /// إحصائيات الوكيل الديناميكي
    /// </summary>
    public class DynamicAgentStatistics
    {
        public string AgentType { get; set; }
        public int TotalExecutions { get; set; }
        public double SuccessRate { get; set; }
        public float AverageConfidence { get; set; }
        public Dictionary<string, int> CommonErrors { get; set; } = new();
        public string ImprovementTrend { get; set; }
    }
}
