using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.Core;
using Wisc.Mind.DynamicAgents.Semantic;

namespace Wisc.Mind.DynamicAgents.LLM
{
    /// <summary>
    /// منفذ LLM للوكلاء - يبعت الـ Prompt للـ LLM ويستلم النتيجة
    /// </summary>
    public class LLMAgentExecutor
    {
        private readonly ILLMClient _llmClient;
        private readonly LLMAgentPromptGenerator _promptGenerator;
        private readonly ILogger<LLMAgentExecutor> _logger;

        public LLMAgentExecutor(
            ILLMClient llmClient,
            LLMAgentPromptGenerator promptGenerator,
            ILogger<LLMAgentExecutor> logger)
        {
            _llmClient = llmClient;
            _promptGenerator = promptGenerator;
            _logger = logger;
        }

        /// <summary>
        /// تنفيذ وكيل باستخدام LLM
        /// </summary>
        public async Task<AgentResult> ExecuteWithLLMAsync(
            string agentType,
            AgentSemanticProfile semanticProfile,
            AgentNeed need,
            AgentContext context,
            AgentRequest request)
        {
            // 1. توليد الـ System Prompt
            var systemPrompt = _promptGenerator.GenerateSystemPrompt(agentType, semanticProfile, need);
            
            // 2. إنشاء الـ LLM Request
            var llmRequest = _promptGenerator.CreateLLMRequest(agentType, systemPrompt, context, request);
            
            _logger.LogInformation("🤖 Executing {AgentType} with LLM...", agentType);

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                // 3. إرسال للـ LLM
                var llmResponse = await _llmClient.SendAsync(new LLMChatRequest
                {
                    SystemPrompt = llmRequest.SystemPrompt,
                    UserPrompt = llmRequest.UserPrompt,
                    Temperature = llmRequest.Temperature,
                    MaxTokens = llmRequest.MaxTokens
                });

                stopwatch.Stop();

                // 4. تحليل الـ Response
                var result = ParseLLMResponse(agentType, llmResponse, request, context);
                
                // 5. إضافة Metadata
                result.Output["_metadata"] = new Dictionary<string, object>
                {
                    { "agent_type", agentType },
                    { "is_dynamic", true },
                    { "llm_model", llmResponse.Model },
                    { "response_time_ms", stopwatch.ElapsedMilliseconds },
                    { "input_tokens", llmResponse.InputTokens },
                    { "output_tokens", llmResponse.OutputTokens },
                    { "system_prompt_length", systemPrompt.Length }
                };

                _logger.LogInformation("✅ {AgentType} completed in {Time}ms", agentType, stopwatch.ElapsedMilliseconds);

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                _logger.LogError(ex, "❌ {AgentType} failed after {Time}ms", agentType, stopwatch.ElapsedMilliseconds);

                return new AgentResult
                {
                    Success = false,
                    AgentId = agentType,
                    ErrorMessage = $"LLM execution failed: {ex.Message}",
                    Logs = new List<string> { $"Failed after {stopwatch.ElapsedMilliseconds}ms" }
                };
            }
        }

        private AgentResult ParseLLMResponse(string agentType, LLMChatResponse response, AgentRequest request, AgentContext context)
        {
            try
            {
                // محاولة تحليل JSON
                var jsonDoc = System.Text.Json.JsonDocument.Parse(response.Content);
                var output = new Dictionary<string, object>();

                foreach (var property in jsonDoc.RootElement.EnumerateObject())
                {
                    output[property.Name] = ParseJsonElement(property.Value);
                }

                return new AgentResult
                {
                    Success = true,
                    AgentId = agentType,
                    Output = output,
                    Logs = new List<string> { "LLM response parsed successfully" }
                };
            }
            catch (System.Text.Json.JsonException)
            {
                // لو الـ Response مش JSON صالح، نحطه كـ raw text
                return new AgentResult
                {
                    Success = true,
                    AgentId = agentType,
                    Output = new Dictionary<string, object>
                    {
                        { "raw_response", response.Content },
                        { "parsed", false }
                    },
                    Logs = new List<string> { "Response is not valid JSON, returned as raw text" }
                };
            }
        }

        private object ParseJsonElement(System.Text.Json.JsonElement element)
        {
            switch (element.ValueKind)
            {
                case System.Text.Json.JsonValueKind.String:
                    return element.GetString();
                case System.Text.Json.JsonValueKind.Number:
                    if (element.TryGetInt32(out var intVal)) return intVal;
                    if (element.TryGetInt64(out var longVal)) return longVal;
                    if (element.TryGetDouble(out var doubleVal)) return doubleVal;
                    return element.GetDecimal();
                case System.Text.Json.JsonValueKind.True:
                    return true;
                case System.Text.Json.JsonValueKind.False:
                    return false;
                case System.Text.Json.JsonValueKind.Array:
                    return element.EnumerateArray().Select(ParseJsonElement).ToList();
                case System.Text.Json.JsonValueKind.Object:
                    var dict = new Dictionary<string, object>();
                    foreach (var prop in element.EnumerateObject())
                    {
                        dict[prop.Name] = ParseJsonElement(prop.Value);
                    }
                    return dict;
                default:
                    return null;
            }
        }
    }

    /// <summary>
    /// واجهة عميل LLM
    /// </summary>
    public interface ILLMClient
    {
        Task<LLMChatResponse> SendAsync(LLMChatRequest request);
    }

    public class LLMChatRequest
    {
        public string SystemPrompt { get; set; }
        public string UserPrompt { get; set; }
        public double Temperature { get; set; } = 0.3;
        public int MaxTokens { get; set; } = 2000;
        public string Model { get; set; } = "gemini-flash"; // gemini-flash or gemini-pro
    }

    public class LLMChatResponse
    {
        public string Content { get; set; }
        public string Model { get; set; }
        public int InputTokens { get; set; }
        public int OutputTokens { get; set; }
    }
}
