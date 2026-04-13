using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.Core;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;

namespace Wisc.Mind.DynamicAgents.Examples
{
    /// <summary>
    /// مثال: المدير بيضيف وكلاء لوحده بناءً على الطلب
    /// </summary>
    public class DynamicAgentCreationExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("============================================================");
            Console.WriteLine("    MANAGER CREATES AGENTS DYNAMICALLY");
            Console.WriteLine("============================================================\n");

            // Setup system with dynamic creation enabled
            var orchestrator = SetupOrchestratorWithDynamicCreation();

            // Show available agents before
            Console.WriteLine("BEFORE: Registered Agents:");
            Console.WriteLine("(Registry display not available in this version)");

            // Example 1: Loan request - manager will discover need and create LoanProcessor
            Console.WriteLine("\n" + new string('=', 60));
            Console.WriteLine("EXAMPLE 1: Loan request - Manager will create LoanProcessor");
            Console.WriteLine(new string('=', 60));
            
            await RunExample(orchestrator, "I gave Mohamed a loan of 5000 EGP for 3 months");

            // Example 2: Report request - manager will create ReportGenerator
            Console.WriteLine("\n" + new string('=', 60));
            Console.WriteLine("EXAMPLE 2: Report request - Manager will create ReportGenerator");
            Console.WriteLine(new string('=', 60));
            
            await RunExample(orchestrator, "I want a report of total monthly sales");

            // Example 3: Complex request - manager will create multiple agents
            Console.WriteLine("\n" + new string('=', 60));
            Console.WriteLine("EXAMPLE 3: Complex request - Manager will create Inventory + Notification");
            Console.WriteLine(new string('=', 60));
            
            await RunExample(orchestrator, "Inventory reached minimum and I need alert when new stock arrives");

            Console.WriteLine("\n============================================================");
            Console.WriteLine("    All Dynamic Creation Examples Completed!");
            Console.WriteLine("============================================================");
        }

        /// <summary>
        /// [REFACTORED] Uses RAG Engine instead of static agents
        /// Agents are now loaded dynamically from database prompts via vector search
        /// </summary>
        private static DynamicAgentOrchestrator SetupOrchestratorWithDynamicCreation()
        {
            var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());

            // RAG-based system - no static agent registration needed
            // The RagOrchestrator loads agents dynamically from database
            var registry = new AgentRegistry(loggerFactory.CreateLogger<AgentRegistry>());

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
                    MaxAgentsPerRequest = 15,
                    StopOnFailure = false,
                    EnableDynamicAgentCreation = false // RAG handles this now
                }
            );

            return orchestrator;
        }

        private static async Task RunExample(DynamicAgentOrchestrator orchestrator, string speech)
        {
            Console.WriteLine($"\nUser: \"{speech}\"\n");

            var request = new AgentRequest
            {
                UserSpeech = speech,
                SessionId = Guid.NewGuid()
            };

            // Manager analyzes, creates agents if needed, and executes everything
            var result = await orchestrator.RunAsync(request);
            
            result.PrintSummary();
        }
    }

    public class DynamicCreationExplainer
    {
        public static void PrintExplanation()
        {
            Console.WriteLine(@"
============================================================
     How does the manager add agents automatically?
============================================================

1. ANALYSIS PHASE (Request Analysis)
    - Manager analyzes user speech: ""I gave Mohamed a loan of 5000""
    - Detects intent: loan + debt
    - Checks existing agents

2. NEED DETECTION
    - Manager asks: ""Is there an agent that handles loans?""
    - If not -> saves the need:
        * Required: loan_processor
        * Keywords: [loan, advance, debt, interest]
        * Dependencies: [intent_analyzer, contact_resolver]

3. DYNAMIC CREATION
    - Manager goes to AgentFactory
    - Factory selects appropriate template (LoanProcessorTemplate)
    - Template builds agent with all properties:
        * AgentId: loan_processor
        * DisplayName: loan_processor
        * ExecuteLogic: loan processing code
        * Dependencies: predefined

4. REGISTRATION
    - New agent is registered in AgentRegistry
    - Becomes available for immediate use

5. EXECUTION
    - Manager runs the new agent like any other
    - Agent processes request and returns result

============================================================
     Examples of agents the manager can create:
============================================================

| Detected Intent      | Created Agent       | Dependencies       |
|----------------------|---------------------|--------------------|
| loan, debt          | loan_processor      | intent_analyzer    |
| invoice, sale        | invoice_processor   | intent_analyzer    |
| report, stats        | report_generator    | intent, schema, sql|
| alert, reminder      | notification_sched. | intent_analyzer    |
| currency, exchange   | currency_converter  | intent_analyzer    |
| inventory, stock     | inventory_manager   | intent, schema     |

============================================================
     Benefit: The manager learns and expands automatically!
============================================================
");
        }
    }
}
