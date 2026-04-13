using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Wisc.Mind.DynamicAgents.Core;
using Wisc.Mind.DynamicAgents.Rag;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;

namespace Wisc.Mind.DynamicAgents.Examples
{
    /// <summary>
    /// مثال استخدام الديناميك اوركستريتر - المدير بيحدد الوكلاء ويشتغلهم
    /// </summary>
    public class DynamicOrchestratorExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("═══════════════════════════════════════════════════════════");
            Console.WriteLine("    🤖 DYNAMIC AGENT ORCHESTRATOR - USAGE EXAMPLE");
            Console.WriteLine("═══════════════════════════════════════════════════════════\n");

            // 1. تجهيز النظام
            var orchestrator = SetupOrchestrator();

            // 2. عرض الوكلاء المتاحة (من قاعدة البيانات عبر RAG)
            Console.WriteLine("RAG Engine initialized - agents loaded dynamically from database");

            // 3. تشغيل أمثلة مختلفة
            await Example1_InvoiceAndLoan();
            await Example2_QueryOnly();
            await Example3_ComplexMultiIntent();

            Console.WriteLine("\n═══════════════════════════════════════════════════════════");
            Console.WriteLine("    ✅ All Examples Completed Successfully!");
            Console.WriteLine("═══════════════════════════════════════════════════════════");
        }

        /// <summary>
        /// [REFACTORED] Now uses RAG Engine instead of static agents
        /// The system relies on RagOrchestrator with LLM-powered intent classification
        /// </summary>
        private static DynamicAgentOrchestrator SetupOrchestrator()
        {
            var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());

            // RAG-based system - agents are dynamically loaded from database prompts
            // No static agent registration needed - the RagOrchestrator handles everything
            var registry = new AgentRegistry(loggerFactory.CreateLogger<AgentRegistry>());

            // إعداد المُدير
            var dependencyResolver = new AgentDependencyResolver();
            // [REMOVED] AgentNeedsAnalyzer - replaced by RAG Engine
            var agentFactory = new DynamicAgentFactory(loggerFactory.CreateLogger<DynamicAgentFactory>());
            var orchestrator = new DynamicAgentOrchestrator(
                registry,
                dependencyResolver,
                agentFactory,
                loggerFactory.CreateLogger<DynamicAgentOrchestrator>(),
                new OrchestratorConfiguration
                {
                    MinimumConfidence = 0.2,
                    MaxAgentsPerRequest = 10,
                    StopOnFailure = false,
                    EnableDynamicAgentCreation = false // RAG handles this now
                }
            );

            return orchestrator;
        }

        /// <summary>
        /// مثال 1: سلفة + فاتورة - المدير يختار IntentAnalyzer + InvoiceBuilder + Validator</summary>
        private static async Task Example1_InvoiceAndLoan()
        {
            Console.WriteLine("\n┌─────────────────────────────────────────────────────────┐");
            Console.WriteLine("│  EXAMPLE 1: سلفة + فاتورة شراء                          │");
            Console.WriteLine("│  \"سلفت محمد 5000 واشتريت منه 3 كراتين بيبسي\"           │");
            Console.WriteLine("└─────────────────────────────────────────────────────────┘\n");

            var orchestrator = SetupOrchestrator();

            var request = new AgentRequest
            {
                UserSpeech = "سلفت محمد 5000 واشتريت منه 3 كراتين بيبسي",
                SessionId = Guid.NewGuid()
            };

            // المدير بيحلل ويشتغل كل حاجة
            var result = await orchestrator.RunAsync(request);
            result.PrintSummary();
        }

        /// <summary>
        /// مثال 2: استعلام فقط - المدير يختار IntentAnalyzer + SchemaAnalyzer + SQLGenerator + Validator</summary>
        private static async Task Example2_QueryOnly()
        {
            Console.WriteLine("\n┌─────────────────────────────────────────────────────────┐");
            Console.WriteLine("│  EXAMPLE 2: استعلام عن المخزون                         │");
            Console.WriteLine("│  \"عايز أعرف كم كرتونة مياه موجودة في المخزن\"           │");
            Console.WriteLine("└─────────────────────────────────────────────────────────┘\n");

            var orchestrator = SetupOrchestrator();

            var request = new AgentRequest
            {
                UserSpeech = "عايز أعرف كم كرتونة مياه موجودة في المخزن",
                SessionId = Guid.NewGuid()
            };

            var result = await orchestrator.RunAsync(request);
            result.PrintSummary();
        }

        /// <summary>
        /// مثال 3: طلب معقد - المدير بيحدد الوكلاء اللي محتاجينها</summary>
        private static async Task Example3_ComplexMultiIntent()
        {
            Console.WriteLine("\n┌─────────────────────────────────────────────────────────┐");
            Console.WriteLine("│  EXAMPLE 3: معاملة معقدة                                 │");
            Console.WriteLine("│  \"بعت لخالد 5 كراتين مياه وسلفته 3000 جنيه\"             │");
            Console.WriteLine("└─────────────────────────────────────────────────────────┘\n");

            var orchestrator = SetupOrchestrator();

            var request = new AgentRequest
            {
                UserSpeech = "بعت لخالد 5 كراتين مياه وسلفته 3000 جنيه",
                SessionId = Guid.NewGuid()
            };

            var result = await orchestrator.RunAsync(request);
            result.PrintSummary();
        }
    }

    /// <summary>
    /// امتداد للوصول للـ Registry من بره
    /// </summary>
    public static class OrchestratorExtensions
    {
        public static AgentRegistry Registry(this DynamicAgentOrchestrator orchestrator)
        {
            // This is a simplified example - in production use DI
            return new AgentRegistry(new NullLogger<AgentRegistry>());
        }
    }

    /// <summary>
    /// مثال الاستخدام في تطبيق حقيقي (ASP.NET Core) - RAG Edition
    /// </summary>
    public class RealWorldUsageExample
    {
        /*
        // Program.cs - تسجيل خدمات RAG
        // Static agents removed - using RAG Engine instead
        services.AddScoped<IRagOrchestrator, RagOrchestrator>();
        services.AddScoped<IMetadataContextBuilder, MetadataContextBuilder>();
        services.AddScoped<ICommandGenerator, CommandGenerator>();
        services.AddScoped<IValidationEngine, ValidationEngine>();
        services.AddScoped<HierarchicalMetadataFetcher>();

        // Controller - using RAG
        public class SmartQueryController : ControllerBase
        {
            private readonly IRagOrchestrator _ragOrchestrator;

            public SmartQueryController(IRagOrchestrator ragOrchestrator)
            {
                _ragOrchestrator = ragOrchestrator;
            }

            [HttpPost("process")]
            public async Task<IActionResult> ProcessSpeech([FromBody] ProcessRequest request)
            {
                // RAG Engine handles everything - no static agents needed
                var result = await _ragOrchestrator.ProcessAsync(
                    request.Speech, 
                    request.DatabaseName,
                    request.TenantId);

                return Ok(new
                {
                    success = result.Success,
                    generatedSql = result.GeneratedSql,
                    explanation = result.Explanation,
                    executionTime = result.ExecutionTimeMs
                });
            }
        }
        */
    }
}
