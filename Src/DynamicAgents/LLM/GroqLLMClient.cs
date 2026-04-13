using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Wisc.Mind.DynamicAgents.LLM
{
    /// <summary>
    /// Groq LLM Client - Ultra-fast inference for open-source models
    /// OpenAI-compatible API endpoint
    /// </summary>
    public class GroqLLMClient : ILLMClient
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<GroqLLMClient> _logger;
        private readonly HttpClient _httpClient;
        
        private const string GroqApiUrl = "https://api.groq.com/openai/v1/chat/completions";

        public GroqLLMClient(
            IConfiguration configuration,
            ILogger<GroqLLMClient> logger,
            HttpClient httpClient)
        {
            _configuration = configuration;
            _logger = logger;
            _httpClient = httpClient;
        }

        /// <summary>
        /// إرسال request للـ Groq API
        /// Includes retry logic for 429 TooManyRequests errors
        /// </summary>
        public async Task<LLMChatResponse> SendAsync(LLMChatRequest request)
        {
            var apiKey = GetApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                _logger.LogError("❌ Groq API Key not configured");
                throw new InvalidOperationException("Groq API Key is missing. Set GROQ_API_KEY environment variable or Groq:ApiKey in configuration.");
            }

            // Groq model mapping - use request.Model or default to fast Llama 3.1 8B
            var model = request.Model?.ToLower() switch
            {
                "llama-3.1-70b" => "llama-3.1-70b-versatile",
                "llama-3.1-8b" => "llama-3.1-8b-instant",
                "mixtral" => "mixtral-8x7b-32768",
                "gemma" => "gemma2-9b-it",
                _ => "llama-3.1-8b-instant" // Default: fastest, cheapest
            };

            var requestBody = new
            {
                model = model,
                messages = new[]
                {
                    new { role = "system", content = request.SystemPrompt },
                    new { role = "user", content = request.UserPrompt }
                },
                temperature = request.Temperature,
                max_tokens = request.MaxTokens,
                response_format = new { type = "text" }
            };

            // Serialize request body once
            var jsonBody = JsonSerializer.Serialize(requestBody, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            });

            // Retry configuration for 429 errors
            const int maxRetries = 2;
            const int baseBackoffMs = 2000; // Start with 2s backoff

            for (int attempt = 0; attempt <= maxRetries; attempt++)
            {
                try
                {
                    _logger.LogDebug("� Sending request to Groq API... Model: {Model} | Attempt: {Attempt}/{Max}",
                        model, attempt + 1, maxRetries + 1);

                    // Create request
                    using var httpRequest = new HttpRequestMessage(HttpMethod.Post, GroqApiUrl);
                    httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    httpRequest.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                    httpRequest.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

                    // Groq is FAST - use shorter timeout
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

                    var response = await _httpClient.SendAsync(httpRequest, cts.Token);

                    // Handle 429 TooManyRequests with retry
                    if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                    {
                        if (attempt < maxRetries)
                        {
                            var backoffMs = baseBackoffMs * (attempt + 1); // 2s, then 4s
                            _logger.LogWarning("⚠️ Groq rate limit (429) hit. Retrying in {Ms}ms... (Attempt {Current}/{Max})",
                                backoffMs, attempt + 1, maxRetries);
                            await Task.Delay(backoffMs);
                            continue; // Retry
                        }

                        // Max retries exceeded
                        var errorContent429 = await response.Content.ReadAsStringAsync();
                        _logger.LogError("❌ Groq API rate limit exceeded after {MaxRetries} retries: {Error}",
                            maxRetries, errorContent429);
                        throw new HttpRequestException($"Groq API rate limit exceeded: {response.StatusCode} - {errorContent429}");
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        var errorContent = await response.Content.ReadAsStringAsync();
                        _logger.LogError("❌ Groq API error: {StatusCode} - {Error}",
                            response.StatusCode, errorContent);

                        throw new HttpRequestException($"Groq API error: {response.StatusCode} - {errorContent}");
                    }

                    var responseJson = await response.Content.ReadAsStringAsync();
                    _logger.LogDebug("📥 Response: {Response}", responseJson);

                    return ParseGroqResponse(responseJson, model);
                }
                catch (OperationCanceledException)
                {
                    _logger.LogError("❌ Groq API request timed out after 30 seconds");
                    throw new HttpRequestException("Groq API request timed out.");
                }
                catch (HttpRequestException) when (attempt < maxRetries)
                {
                    // Re-throw HttpRequestException unless it's a 429 (handled above)
                    throw;
                }
                catch (Exception ex) when (attempt < maxRetries)
                {
                    // Retry on other transient errors
                    var backoffMs = baseBackoffMs * (attempt + 1);
                    _logger.LogWarning(ex, "⚠️ Groq API call failed. Retrying in {Ms}ms... (Attempt {Current}/{Max})",
                        backoffMs, attempt + 1, maxRetries);
                    await Task.Delay(backoffMs);
                }
            }

            // Should not reach here, but just in case
            throw new HttpRequestException("Groq API call failed after maximum retries.");
        }

        /// <summary>
        /// تحليل رد Groq (OpenAI format)
        /// </summary>
        private LLMChatResponse ParseGroqResponse(string json, string model)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                
                // Extract text from choices[0].message.content
                var choices = doc.RootElement.GetProperty("choices");
                var first = choices[0];
                var message = first.GetProperty("message");
                var text = message.GetProperty("content").GetString();

                if (string.IsNullOrWhiteSpace(text))
                {
                    _logger.LogError("❌ Groq returned empty content");
                    throw new InvalidOperationException("Empty response from Groq");
                }

                // Extract token usage
                int inputTokens = 0;
                int outputTokens = 0;
                
                if (doc.RootElement.TryGetProperty("usage", out var usage))
                {
                    if (usage.TryGetProperty("prompt_tokens", out var promptTokens))
                        inputTokens = promptTokens.GetInt32();
                    if (usage.TryGetProperty("completion_tokens", out var completionTokens))
                        outputTokens = completionTokens.GetInt32();
                }

                _logger.LogInformation("✅ Groq response | Model: {Model} | Tokens: {Input} in / {Output} out | Speed: FAST ⚡", 
                    model, inputTokens, outputTokens);

                return new LLMChatResponse
                {
                    Content = text.Trim(),
                    Model = $"groq-{model}",
                    InputTokens = inputTokens,
                    OutputTokens = outputTokens
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to parse Groq response: {Json}", json);
                throw new InvalidOperationException($"Failed to parse Groq response: {ex.Message}", ex);
            }
        }

        private string GetApiKey()
        {
            // Priority: Environment variable > Configuration
            var envKey = Environment.GetEnvironmentVariable("GROQ_API_KEY");
            if (!string.IsNullOrWhiteSpace(envKey))
                return envKey;

            return _configuration["Groq:ApiKey"];
        }
    }
}
