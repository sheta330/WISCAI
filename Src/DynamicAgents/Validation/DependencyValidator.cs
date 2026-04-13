using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.Core;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Wisc.Mind.DynamicAgents.Validation
{
    /// <summary>
    /// مدقق الاعتماديات - يتأكد أن الوكلاء التابعة موجودة ومخرجاتها متاحة
    /// </summary>
    public class DependencyValidator
    {
        private readonly AgentRegistry _registry;
        private readonly WiscMindDbContext _dbContext;
        private readonly ILogger<DependencyValidator> _logger;

        public DependencyValidator(
            AgentRegistry registry,
            WiscMindDbContext dbContext,
            ILogger<DependencyValidator> logger)
        {
            _registry = registry;
            _dbContext = dbContext;
            _logger = logger;
        }

        /// <summary>
        /// التحقق من اعتماديات الوكيل قبل إنشائه
        /// </summary>
        public async Task<DependencyValidationResult> ValidateDependenciesAsync(
            string agentId, 
            List<string> dependencies,
            AgentContext context = null)
        {
            var result = new DependencyValidationResult
            {
                AgentId = agentId,
                IsValid = true,
                MissingDependencies = new List<string>(),
                AvailableDependencies = new List<DependencyInfo>(),
                ExpectedOutputs = new Dictionary<string, List<string>>(),
                ValidationMessages = new List<string>()
            };

            _logger.LogInformation("🔍 Validating dependencies for agent: {AgentId}", agentId);

            foreach (var depId in dependencies)
            {
                // 1. التحقق من وجود الوكيل في الـ Registry
                var depAgent = _registry.GetAgent(depId);
                
                if (depAgent == null)
                {
                    result.MissingDependencies.Add(depId);
                    result.IsValid = false;
                    result.ValidationMessages.Add($"❌ Dependency '{depId}' not found in registry");
                    continue;
                }

                // 2. التحقق من أن الوكيل التابع اشتغل (لو فيه context)
                bool hasExecuted = context?.HasAgentExecuted(depId) ?? false;

                // 3. الحصول على مخرجات الوكيل التابع المتوقعة
                var expectedOutputs = GetExpectedOutputs(depAgent);

                // 4. التحقق من المخرجات الفعلية (لو فيه context)
                List<string> actualOutputs = new();
                AgentResult actualResult = null;

                if (context != null)
                {
                    actualResult = context.GetAgentResult(depId);
                    if (actualResult?.Success == true)
                    {
                        actualOutputs = actualResult.Output?.Keys?.ToList() ?? new List<string>();
                    }
                }

                var depInfo = new DependencyInfo
                {
                    AgentId = depId,
                    AgentName = depAgent.DisplayName,
                    IsAvailable = true,
                    HasExecuted = hasExecuted,
                    ExpectedOutputs = expectedOutputs,
                    ActualOutputs = actualOutputs,
                    IsOutputValid = actualOutputs.Any() && expectedOutputs.All(eo => 
                        actualOutputs.Any(ao => ao.ToLower().Contains(eo.ToLower()) || 
                                               eo.ToLower().Contains(ao.ToLower())))
                };

                if (!depInfo.IsOutputValid && hasExecuted)
                {
                    depInfo.Warnings.Add($"Expected outputs: {string.Join(", ", expectedOutputs)}");
                    depInfo.Warnings.Add($"Actual outputs: {string.Join(", ", actualOutputs)}");
                }

                result.AvailableDependencies.Add(depInfo);

                // تخزين المتوقع للـ Agent الجديد
                result.ExpectedOutputs[depId] = expectedOutputs;
            }

            if (result.MissingDependencies.Any())
            {
                result.ValidationMessages.Add($"⚠️ Agent {agentId} missing {result.MissingDependencies.Count} dependencies");
                
                // محاولة إنشاء الاعتماديات المفقودة تلقائياً
                result.CanAutoCreate = await CanAutoCreateDependenciesAsync(result.MissingDependencies);
            }
            else
            {
                result.ValidationMessages.Add($"✅ All dependencies for {agentId} are available");
            }

            _logger.LogInformation("Dependency validation for {AgentId}: {IsValid}", 
                agentId, result.IsValid);

            return result;
        }

        /// <summary>
        /// الحصول على المخرجات المتوقعة من وكيل بناءً على نوعه
        /// </summary>
        private List<string> GetExpectedOutputs(IAgent agent)
        {
            return agent.AgentId switch
            {
                "intent_analyzer" => new List<string> { "intents", "primary_intent", "detected_contacts", "detected_amounts", "speech_language" },
                "schema_analyzer" => new List<string> { "relevant_tables", "schema_version", "total_tables", "cache_hit" },
                "entity_resolver" => new List<string> { "contacts", "products", "warehouses", "entities" },
                "contact_resolver" => new List<string> { "contact_id", "contact_name", "is_new_contact" },
                "product_resolver" => new List<string> { "product_id", "product_name", "unit_price", "stock_quantity" },
                "sql_generator" => new List<string> { "generated_sql", "query_type", "estimated_rows", "execution_plan" },
                "validator" => new List<string> { "is_valid", "errors", "warnings", "can_proceed" },
                "loan_processor" => new List<string> { "loan_type", "principal_amount", "interest_rate", "total_due", "borrower", "installments" },
                "invoice_builder" => new List<string> { "transaction_type", "contact", "items", "totals", "payment" },
                _ => new List<string> { "output", "data", "result" }
            };
        }

        /// <summary>
        /// التحقق إذا كان ممكن إنشاء الاعتماديات المفقودة تلقائياً
        /// </summary>
        private async Task<bool> CanAutoCreateDependenciesAsync(List<string> missingDeps)
        {
            // Core agents يمكن إنشاؤها دائماً
            var coreAgents = new[] { "intent_analyzer", "schema_analyzer", "validator" };
            
            foreach (var d in missingDeps)
            {
                if (coreAgents.Contains(d))
                    continue;
                    
                if (!await IsTemplateAvailableAsync(d))
                    return false;
            }
            
            return true;
        }

        private async Task<bool> IsTemplateAvailableAsync(string agentType)
        {
            // التحقق من وجود قالب في AgentPrompts table
            var hasTemplate = await _dbContext.AgentPrompts
                .AnyAsync(p => p.AgentName == agentType && p.IsActive);
            
            return hasTemplate;
        }

        /// <summary>
        /// طباعة تقرير التحقق
        /// </summary>
        public void PrintValidationReport(DependencyValidationResult result)
        {
            Console.WriteLine("\n╔══════════════════════════════════════════════════════════╗");
            Console.WriteLine("║        🔍 DEPENDENCY VALIDATION REPORT                   ║");
            Console.WriteLine("╠══════════════════════════════════════════════════════════╣");
            Console.WriteLine($"║  Agent: {result.AgentId}");
            Console.WriteLine($"║  Status: {(result.IsValid ? "✅ VALID" : "❌ INVALID")}");
            Console.WriteLine("╠══════════════════════════════════════════════════════════╣");

            if (result.AvailableDependencies.Any())
            {
                Console.WriteLine("║  Available Dependencies:");
                foreach (var dep in result.AvailableDependencies)
                {
                    var execIcon = dep.HasExecuted ? "✅" : "⏳";
                    var outputIcon = dep.IsOutputValid ? "📦" : "⚠️";
                    Console.WriteLine($"║    {execIcon} {dep.AgentName} ({dep.AgentId}) {outputIcon}");
                    
                    if (dep.ExpectedOutputs?.Any() == true)
                    {
                        Console.WriteLine($"║      Expected: {string.Join(", ", dep.ExpectedOutputs.Take(3))}...");
                    }
                    
                    if (dep.Warnings?.Any() == true)
                    {
                        foreach (var warning in dep.Warnings)
                        {
                            Console.WriteLine($"║      ⚠️  {warning}");
                        }
                    }
                }
            }

            if (result.MissingDependencies.Any())
            {
                Console.WriteLine("║");
                Console.WriteLine("║  ❌ Missing Dependencies:");
                foreach (var missing in result.MissingDependencies)
                {
                    Console.WriteLine($"║    - {missing}");
                }
                Console.WriteLine($"║  Can Auto-Create: {(result.CanAutoCreate ? "✅ YES" : "❌ NO")}");
            }

            Console.WriteLine("╚══════════════════════════════════════════════════════════╝");
        }
    }

    /// <summary>
    /// نتيجة التحقق من الاعتماديات
    /// </summary>
    public class DependencyValidationResult
    {
        public string AgentId { get; set; }
        public bool IsValid { get; set; }
        public List<string> MissingDependencies { get; set; } = new();
        public List<DependencyInfo> AvailableDependencies { get; set; } = new();
        public Dictionary<string, List<string>> ExpectedOutputs { get; set; } = new();
        public List<string> ValidationMessages { get; set; } = new();
        public bool CanAutoCreate { get; set; }
    }

    /// <summary>
    /// معلومات اعتمادية واحدة
    /// </summary>
    public class DependencyInfo
    {
        public string AgentId { get; set; }
        public string AgentName { get; set; }
        public bool IsAvailable { get; set; }
        public bool HasExecuted { get; set; }
        public List<string> ExpectedOutputs { get; set; } = new();
        public List<string> ActualOutputs { get; set; } = new();
        public bool IsOutputValid { get; set; }
        public List<string> Warnings { get; set; } = new();
    }
}
