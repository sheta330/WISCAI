using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.LLM;

namespace Wisc.Mind.Examples
{
    /// <summary>
    /// مثال على استخدام Gemini LLM Integration
    /// </summary>
    public class LLMIntegrationExample
    {
        public static async Task RunExampleAsync()
        {
            // ========== Setup ==========
            var configuration = new ConfigurationBuilder()
                .AddEnvironmentVariables()
                .AddInMemoryCollection(new Dictionary<string, string>
                {
                    ["Gemini:ApiKey"] = Environment.GetEnvironmentVariable("WISC_GEMINI_API_KEY") ?? "YOUR_API_KEY"
                })
                .Build();

            var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
            var httpClient = new HttpClient();

            // ========== Example 1: Direct LLM Client ==========
            Console.WriteLine("=== Example 1: Direct LLM Client ===\n");
            
            var llmClient = new GeminiLLMClient(
                configuration,
                loggerFactory.CreateLogger<GeminiLLMClient>(),
                httpClient);

            var llmRequest = new LLMChatRequest
            {
                SystemPrompt = "You are an Arabic ERP assistant. Respond in Arabic.",
                UserPrompt = "عايز أعمل فاتورة بيع لمحمد لكرتونة مياه",
                Temperature = 0.3,
                MaxTokens = 500,
                Model = "gemini-flash"
            };

            try
            {
                var llmResponse = await llmClient.SendAsync(llmRequest);
                Console.WriteLine($"Response: {llmResponse.Content}");
                Console.WriteLine($"Model: {llmResponse.Model}");
                Console.WriteLine($"Input Tokens: {llmResponse.InputTokens}");
                Console.WriteLine($"Output Tokens: {llmResponse.OutputTokens}\n");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}\n");
            }

            // ========== Example 2: Intent Classification ==========
            Console.WriteLine("=== Example 2: Intent Classification ===\n");

            // Task 3: Create mock context provider for the example
            var mockContextProvider = new MockIntentContextProvider();

            var intentClassifier = new GeminiIntentClassifier(
                configuration,
                loggerFactory.CreateLogger<GeminiIntentClassifier>(),
                httpClient,
                mockContextProvider);

            var testInputs = new[]
            {
                "سلفت محمد 5000 جنيه واشتريت منه 3 كراتين بيبسي",
                "عايز أشوف فواتير اليوم",
                "بعت لأحمد 5 كراتين مياه بـ 150 جنيه",
                "مرحبا، صباح الخير"
            };

            foreach (var input in testInputs)
            {
                try
                {
                    Console.WriteLine($"Input: {input}");
                    var result = await intentClassifier.ClassifyAsync(input);
                    
                    Console.WriteLine($"  Primary Intent: {result.PrimaryIntent}");
                    Console.WriteLine($"  Confidence: {result.ConfidenceScore:F2}");
                    Console.WriteLine($"  Requires Complex: {result.RequiresComplexAnalysis}");
                    Console.WriteLine($"  Tables: {string.Join(", ", result.RequiredTables)}");
                    
                    if (result.Entities?.Count > 0)
                    {
                        Console.WriteLine($"  Entities:");
                        foreach (var entity in result.Entities)
                        {
                            Console.WriteLine($"    - {entity.Type}: {entity.Value} (from '{entity.OriginalText}')");
                        }
                    }
                    Console.WriteLine();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  Error: {ex.Message}\n");
                }
            }

            // ========== Example 3: AI Orchestration ==========
            Console.WriteLine("=== Example 3: AI Orchestration ===\n");

            var fallbackHandler = new DefaultFallbackHandler(
                loggerFactory.CreateLogger<DefaultFallbackHandler>());

            var orchestrationService = new AIOrchestrationService(
                intentClassifier,
                fallbackHandler,
                loggerFactory.CreateLogger<AIOrchestrationService>());

            var voiceRequest = new VoiceInputRequest
            {
                VoiceText = "سلفت محمد 5000 جنيه واشتريت منه 3 كراتين بيبسي",
                SessionId = Guid.NewGuid().ToString(),
                UserId = "user-123",
                TenantId = "tenant-456",
                PreferredLanguage = "ar"
            };

            try
            {
                var aiResult = await orchestrationService.ProcessVoiceInputAsync(voiceRequest);
                
                Console.WriteLine($"Status: {aiResult.Status}");
                Console.WriteLine($"Intent: {aiResult.IntentType}");
                Console.WriteLine($"Message: {aiResult.Message}");
                Console.WriteLine($"Can Proceed: {aiResult.CanProceed}");
                Console.WriteLine($"Used Model: {aiResult.UsedModel}");
                Console.WriteLine($"Processing Time: {aiResult.ProcessingTimeMs}ms");
                Console.WriteLine($"Estimated Cost: ${aiResult.EstimatedCost:F4}");
                Console.WriteLine();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}\n");
            }

            // ========== Example 4: SmartCall Service ==========
            Console.WriteLine("=== Example 4: SmartCall Service ===\n");

            var smartCallService = new SmartCallService(
                intentClassifier,
                orchestrationService,
                loggerFactory.CreateLogger<SmartCallService>(),
                configuration,
                httpClient);

            var smartCallInputs = new[]
            {
                "مرحبا",
                "سلفت محمد 5000",
                "عايز أشوف فواتير اليوم"
            };

            foreach (var input in smartCallInputs)
            {
                try
                {
                    Console.WriteLine($"Input: {input}");
                    var result = await smartCallService.ProcessMessageAsync(
                        input, 
                        Guid.NewGuid().ToString(), 
                        "user-123", 
                        "tenant-456");
                    
                    Console.WriteLine($"  Type: {result.Type}");
                    Console.WriteLine($"  Message: {result.Message}");
                    Console.WriteLine($"  Action: {result.ActionTaken}");
                    Console.WriteLine();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  Error: {ex.Message}\n");
                }
            }

            // ========== Example 5: Health Check ==========
            Console.WriteLine("=== Example 5: Health Check ===\n");

            try
            {
                var health = await orchestrationService.HealthCheckAsync();
                Console.WriteLine($"Is Healthy: {health.IsHealthy}");
                Console.WriteLine($"Status: {health.IntentClassifierStatus}");
                Console.WriteLine($"Last Checked: {health.LastChecked}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Health Check Error: {ex.Message}");
            }

            Console.WriteLine("\n=== Examples Complete ===");
        }
    }

    /// <summary>
    /// Mock implementation for the example
    /// </summary>
    internal class MockIntentContextProvider : IIntentContextProvider
    {
        public Task<string> BuildDynamicSystemPromptAsync(Guid databaseId)
        {
            // Return default prompt for the example
            return Task.FromResult("You are an Intent Classifier for ERP System.");
        }

        public Task<IReadOnlyList<AvailableIntent>> GetAvailableIntentsAsync(Guid databaseId)
        {
            return Task.FromResult<IReadOnlyList<AvailableIntent>>(new List<AvailableIntent>
            {
                new() { IntentName = "SALE", Description = "Selling products" },
                new() { IntentName = "PURCHASE", Description = "Buying products" },
                new() { IntentName = "LOAN_ADVANCE", Description = "Lending money" }
            });
        }

        public Task<DatabaseSchemaContext> GetSchemaContextAsync(Guid databaseId)
        {
            return Task.FromResult(new DatabaseSchemaContext
            {
                DatabaseId = databaseId,
                DatabaseName = "ExampleDB",
                TableNames = new List<string> { "Contacts", "Products", "Transactions" }
            });
        }
    }
}
