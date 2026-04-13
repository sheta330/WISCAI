using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Application.Factories;
using Wisc.Mind.Application.Interfaces;
using Wisc.Mind.Application.Services;

namespace Wisc.Mind.Examples
{
    /// <summary>
    /// Example: Using WISC Mind as a standalone library
    /// This shows how external projects can use WISC AI
    /// </summary>
    public class StandaloneUsageExample
    {
        /// <summary>
        /// Example 1: Initialize and use WISC Mind in any project
        /// </summary>
        public static async Task RunAsync()
        {
            Console.WriteLine("═══════════════════════════════════════════════════");
            Console.WriteLine("  WISC Mind - Standalone Usage Example");
            Console.WriteLine("═══════════════════════════════════════════════════");
            Console.WriteLine();

            // Connection string - WISC_MINED database will be created automatically
            var connectionString = "Host=localhost;Port=1999;Database=postgres;Username=postgres;Password=+-9517538624*aA@";

            // Step 1: Create factory
            var factory = new WiscMindDbContextFactory(connectionString);

            // Step 2: Initialize (creates DB if not exists, deploys schema)
            var context = await factory.InitializeAsync(deploySchema: true);

            Console.WriteLine($"✅ Connected to database: {factory.GetDatabaseName()}");
            Console.WriteLine();

            // Step 3: Create service for operations
            var wiscDb = new WiscMindDatabaseService(context);

            // Step 4: Use WISC AI functions
            await DemoUsageAsync(wiscDb);
        }

        private static async Task DemoUsageAsync(IWiscMindDatabase wiscDb)
        {
            // Example: Get all active AI agents
            Console.WriteLine("🤖 Active AI Agents:");
            var agents = await wiscDb.GetActiveAgentsAsync();
            foreach (var agent in agents)
            {
                Console.WriteLine($"   • {agent.AgentDisplayName} (v{agent.Version}) - {agent.Specialization}");
            }
            Console.WriteLine();

            // Example: Get specific agent
            var intentClassifier = await wiscDb.GetAgentAsync("01_intent_classifier");
            if (intentClassifier != null)
            {
                Console.WriteLine($"✅ Found agent: {intentClassifier.AgentDisplayName}");
                Console.WriteLine($"   Prompt length: {intentClassifier.SystemPrompt?.Length} chars");
            }

            // Example: Create a new AI session
            var session = await wiscDb.CreateSessionAsync(new Domain.Entities.AiSession
            {
                UserId = Guid.NewGuid(),
                TenantId = Guid.NewGuid(),
                OriginalSpeech = "سلفت محمد 5000 جنيه",
                Status = Domain.Entities.SessionStatus.ACTIVE
            });

            Console.WriteLine($"✅ Created session: {session.SessionId}");
            Console.WriteLine();

            Console.WriteLine("═══════════════════════════════════════════════════");
            Console.WriteLine("  WISC Mind is ready to use!");
            Console.WriteLine("═══════════════════════════════════════════════════");
        }
    }

    /// <summary>
    /// Minimal setup for external projects
    /// </summary>
    public class MinimalSetupExample
    {
        /// <summary>
        /// Quick start: 3 lines of code
        /// </summary>
        public static async Task<IWiscMindDatabase> QuickStartAsync(string connectionString)
        {
            // 1 line: Create factory
            var factory = new WiscMindDbContextFactory(connectionString);

            // 2 line: Initialize (auto-creates WISC_MINED if not exists)
            var context = await factory.InitializeAsync();

            // 3 line: Get database service
            var wiscDb = new WiscMindDatabaseService(context);

            return wiscDb;
        }
    }

    /// <summary>
    /// ASP.NET Core Integration Example
    /// </summary>
    public class AspNetCoreIntegration
    {
        /*
        // In Startup.cs or Program.cs:
        
        services.AddSingleton<WiscMindDbContextFactory>(sp => 
        {
            var connString = configuration.GetConnectionString("WiscMind");
            return new WiscMindDbContextFactory(connString);
        });

        services.AddScoped<IWiscMindDatabase>(sp =>
        {
            var factory = sp.GetRequiredService<WiscMindDbContextFactory>();
            var context = factory.CreateContext(); // or InitializeAsync() on startup
            return new WiscMindDatabaseService(context);
        });
        
        // Then inject IWiscMindDatabase in controllers:
        public class MyController : ControllerBase
        {
            private readonly IWiscMindDatabase _wiscDb;
            
            public MyController(IWiscMindDatabase wiscDb)
            {
                _wiscDb = wiscDb;
            }
        }
        */
    }
}
