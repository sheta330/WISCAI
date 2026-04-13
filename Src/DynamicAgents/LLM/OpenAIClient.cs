using System;
using System.ClientModel;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenAI.Chat;

namespace Wisc.Mind.DynamicAgents.LLM
{
    /// <summary>
    /// OpenAI GPT-4o Client using Official OpenAI SDK
    /// Stable, reliable alternative to Gemini
    /// </summary>
    public class OpenAIClient : ILLMClient
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<OpenAIClient> _logger;
        private readonly ChatClient _chatClient;

        public OpenAIClient(
            IConfiguration configuration,
            ILogger<OpenAIClient> logger)
        {
            _configuration = configuration;
            _logger = logger;
            
            var apiKey = GetApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                _logger.LogError("❌ OpenAI API Key not configured. Set OPENAI_API_KEY environment variable or OpenAI:ApiKey in configuration.");
                throw new InvalidOperationException("OpenAI API Key is missing.");
            }
            
            // Initialize OpenAI ChatClient with default model
            _chatClient = new ChatClient("gpt-4o-mini", apiKey);
            _logger.LogInformation("✅ OpenAI Client initialized with model: gpt-4o-mini");
        }

        /// <summary>
        /// إرسال request للـ OpenAI API
        /// </summary>
        public async Task<LLMChatResponse> SendAsync(LLMChatRequest request)
        {
            try
            {
                // Determine model (gpt-4o-mini default, or gpt-4o if specified)
                var model = request.Model?.ToLower() switch
                {
                    "gpt-4o" => "gpt-4o",
                    "gpt-4" => "gpt-4",
                    _ => "gpt-4o-mini"
                };

                _logger.LogDebug("🚀 Sending request to OpenAI API... Model: {Model}", model);

                // Create messages collection
                var messages = new ChatMessage[]
                {
                    new SystemChatMessage(request.SystemPrompt),
                    new UserChatMessage(request.UserPrompt)
                };

                // Set options
                var options = new ChatCompletionOptions
                {
                    Temperature = (float)request.Temperature,
                    MaxOutputTokenCount = request.MaxTokens
                };

                // Call OpenAI API
                ClientResult<ChatCompletion> result;
                if (model != "gpt-4o-mini")
                {
                    // Use specific model if requested
                    var tempClient = new ChatClient(model, GetApiKey());
                    result = await tempClient.CompleteChatAsync(messages, options);
                }
                else
                {
                    result = await _chatClient.CompleteChatAsync(messages, options);
                }

                var completion = result.Value;
                var text = completion.Content[0].Text;

                _logger.LogInformation("✅ OpenAI response received | Model: {Model} | Tokens: {Input} in / {Output} out",
                    model,
                    completion.Usage.InputTokenCount,
                    completion.Usage.OutputTokenCount);

                return new LLMChatResponse
                {
                    Content = text.Trim(),
                    Model = model,
                    InputTokens = completion.Usage.InputTokenCount,
                    OutputTokens = completion.Usage.OutputTokenCount
                };
            }
            catch (ClientResultException ex)
            {
                _logger.LogError(ex, "❌ OpenAI API error: {Status} - {Message}", ex.GetRawResponse()?.Status, ex.Message);
                throw new HttpRequestException($"OpenAI API error: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error calling OpenAI API");
                throw new HttpRequestException($"Unexpected error: {ex.Message}", ex);
            }
        }

        private string GetApiKey()
        {
            // Priority: Environment variable > Configuration
            var envKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            if (!string.IsNullOrWhiteSpace(envKey))
                return envKey;

            return _configuration["OpenAI:ApiKey"];
        }
    }
}
