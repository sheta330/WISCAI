using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Wisc.Mind.DynamicAgents.Core
{
    /// <summary>
    /// سجل الوكلاء - كل الوكلاء المتاحة مسجلة هنا والمدير بيشوفها من هنا
    /// </summary>
    public class AgentRegistry
    {
        private readonly Dictionary<string, IAgent> _agents = new();
        private readonly ILogger<AgentRegistry> _logger;

        public AgentRegistry(ILogger<AgentRegistry> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// تسجيل وكيل جديد</summary>
        public void RegisterAgent(IAgent agent)
        {
            if (_agents.ContainsKey(agent.AgentId))
            {
                _logger.LogWarning("Agent {AgentId} already registered, overwriting", agent.AgentId);
            }
            
            _agents[agent.AgentId] = agent;
            _logger.LogInformation("✅ Registered agent: {DisplayName} ({AgentId}) - Dependencies: {Dependencies}", 
                agent.DisplayName, agent.AgentId, string.Join(", ", agent.Dependencies));
        }

        /// <summary>
        /// تسجيل عدة وكلاء دفعة واحدة</summary>
        public void RegisterAgents(params IAgent[] agents)
        {
            foreach (var agent in agents)
            {
                RegisterAgent(agent);
            }
        }

        /// <summary>
        /// الحصول على وكيل بالمعرف</summary>
        public IAgent GetAgent(string agentId)
        {
            return _agents.TryGetValue(agentId, out var agent) ? agent : null;
        }

        /// <summary>
        /// كل الوكلاء المسجلة</summary>
        public IEnumerable<IAgent> GetAllAgents()
        {
            return _agents.Values.OrderBy(a => a.Priority);
        }

        /// <summary>
        /// البحث عن وكلاء حسب الكلمة المفتاحية</summary>
        public IEnumerable<IAgent> FindAgentsByKeyword(string keyword)
        {
            var lowerKeyword = keyword.ToLower();
            return _agents.Values.Where(a => 
                a.Keywords.Any(k => k.ToLower().Contains(lowerKeyword)));
        }

        /// <summary>
        /// تقييم أي الوكلاء ممكن تشتغل للطلب دا</summary>
        public async Task<List<AgentEvaluation>> EvaluateAllAgentsAsync(AgentRequest request)
        {
            var evaluations = new List<AgentEvaluation>();

            foreach (var agent in _agents.Values)
            {
                try
                {
                    var canHandle = await agent.CanHandleAsync(request);
                    if (canHandle)
                    {
                        // حساب نسبة الثقة بناءً على matching الكلمات المفتاحية
                        var confidence = CalculateConfidence(agent, request);
                        
                        evaluations.Add(new AgentEvaluation
                        {
                            AgentId = agent.AgentId,
                            DisplayName = agent.DisplayName,
                            ConfidenceScore = confidence,
                            RequiredDependencies = agent.Dependencies.ToList(),
                            Reasoning = $"Agent matched with confidence {confidence:P} based on keywords"
                        });
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error evaluating agent {AgentId}", agent.AgentId);
                }
            }

            return evaluations.OrderByDescending(e => e.ConfidenceScore).ToList();
        }

        private double CalculateConfidence(IAgent agent, AgentRequest request)
        {
            var speech = request.UserSpeech?.ToLower() ?? "";
            var matches = agent.Keywords.Count(k => speech.Contains(k.ToLower()));
            return Math.Min(1.0, matches / Math.Max(1.0, agent.Keywords.Count * 0.5));
        }

        /// <summary>
        /// عرض تقرير بالوكلاء المسجلة</summary>
        public void PrintRegistryReport()
        {
            Console.WriteLine("\n╔══════════════════════════════════════════════════════════╗");
            Console.WriteLine("║           🤖 DYNAMIC AGENT REGISTRY REPORT               ║");
            Console.WriteLine("╠══════════════════════════════════════════════════════════╣");
            
            foreach (var agent in _agents.Values.OrderBy(a => a.Priority))
            {
                var deps = agent.Dependencies.Any() ? string.Join(", ", agent.Dependencies) : "None";
                Console.WriteLine($"║  • {agent.DisplayName,-20} (ID: {agent.AgentId})");
                Console.WriteLine($"║    Priority: {agent.Priority} | Deps: {deps}");
                Console.WriteLine($"║    Keywords: {string.Join(", ", agent.Keywords.Take(3))}...");
                Console.WriteLine("║");
            }
            
            Console.WriteLine($"╚══════════════════════════════════════════════════════════╝");
            Console.WriteLine($"   Total Registered: {_agents.Count} agents\n");
        }
    }
}
