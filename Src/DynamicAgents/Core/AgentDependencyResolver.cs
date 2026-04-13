using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisc.Mind.DynamicAgents.Core
{
    /// <summary>
    /// محلل الاعتماديات - بيحدد ترتيب تنفيذ الوكلاء بناءً على اعتمادياتهم
    /// </summary>
    public class AgentDependencyResolver
    {
        /// <summary>
        /// بناء جراف الاعتماديات وترتيب الوكلاء</summary>
        public List<AgentExecutionPlan> ResolveExecutionOrder(
            List<AgentEvaluation> selectedAgents, 
            AgentRegistry registry)
        {
            var plan = new List<AgentExecutionPlan>();
            var visited = new HashSet<string>();
            var temp = new HashSet<string>(); // للكشف عن circular dependencies

            // إضافة الوكلاء المختارة + اعتمادياتهم
            var allRequiredAgentIds = new HashSet<string>();
            
            foreach (var eval in selectedAgents)
            {
                allRequiredAgentIds.Add(eval.AgentId);
                foreach (var dep in eval.RequiredDependencies)
                {
                    allRequiredAgentIds.Add(dep);
                }
            }

            // Topological sort
            foreach (var agentId in allRequiredAgentIds)
            {
                Visit(agentId, registry, visited, temp, plan, allRequiredAgentIds);
            }

            return plan.OrderBy(p => p.ExecutionOrder).ToList();
        }

        private void Visit(
            string agentId, 
            AgentRegistry registry,
            HashSet<string> visited,
            HashSet<string> temp,
            List<AgentExecutionPlan> plan,
            HashSet<string> requiredAgents)
        {
            if (temp.Contains(agentId))
                throw new InvalidOperationException($"Circular dependency detected for agent: {agentId}");
            
            if (visited.Contains(agentId))
                return;

            temp.Add(agentId);

            var agent = registry.GetAgent(agentId);
            if (agent != null)
            {
                // زيارة الاعتماديات الأول
                foreach (var dep in agent.Dependencies)
                {
                    if (requiredAgents.Contains(dep))
                    {
                        Visit(dep, registry, visited, temp, plan, requiredAgents);
                    }
                }
            }

            temp.Remove(agentId);
            visited.Add(agentId);

            plan.Add(new AgentExecutionPlan
            {
                AgentId = agentId,
                ExecutionOrder = plan.Count + 1,
                IsRequired = requiredAgents.Contains(agentId),
                Dependencies = agent?.Dependencies.ToList() ?? new List<string>()
            });
        }

        /// <summary>
        /// عرض خطة التنفيذ</summary>
        public void PrintExecutionPlan(List<AgentExecutionPlan> plan)
        {
            Console.WriteLine("\n╔══════════════════════════════════════════════════════════╗");
            Console.WriteLine("║           📋 EXECUTION PLAN (Dependency Graph)           ║");
            Console.WriteLine("╠══════════════════════════════════════════════════════════╣");

            foreach (var step in plan)
            {
                var depStr = step.Dependencies.Any() 
                    ? $"→ Needs: {string.Join(", ", step.Dependencies)}" 
                    : "→ No dependencies";
                
                var marker = step.IsRequired ? "⭐" : "🔗";
                
                Console.WriteLine($"║  {step.ExecutionOrder,2}. {marker} {step.AgentId,-20} {depStr}");
            }

            Console.WriteLine($"╚══════════════════════════════════════════════════════════╝");
            Console.WriteLine($"   Total Steps: {plan.Count} agents\n");
        }
    }

    /// <summary>
    /// خطة تنفيذ وكيل واحد</summary>
    public class AgentExecutionPlan
    {
        public string AgentId { get; set; }
        public int ExecutionOrder { get; set; }
        public bool IsRequired { get; set; }
        public List<string> Dependencies { get; set; } = new();
    }
}
