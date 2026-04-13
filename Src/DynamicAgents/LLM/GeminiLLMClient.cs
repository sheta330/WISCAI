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
    /// عميل Gemini LLM - يربط بالـ Google Gemini API
    /// </summary>
    public class GeminiLLMClient : ILLMClient
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<GeminiLLMClient> _logger;
        private readonly HttpClient _httpClient;
        
        // Updated to gemini-2.0-flash for better reliability
        private const string GeminiFlashUrl = "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.0-flash:generateContent";
        private const string GeminiProUrl = "https://generativelanguage.googleapis.com/v1beta/models/gemini-1.5-pro:generateContent";

        public GeminiLLMClient(
            IConfiguration configuration,
            ILogger<GeminiLLMClient> logger,
            HttpClient httpClient)
        {
            _configuration = configuration;
            _logger = logger;
            _httpClient = httpClient;
        }

        /// <summary>
        /// إرسال request للـ Gemini API
        /// </summary>
        public async Task<LLMChatResponse> SendAsync(LLMChatRequest request)
        {
            var apiKey = GetApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                _logger.LogError("❌ Gemini API Key not configured");
                throw new InvalidOperationException("Gemini API Key is missing. Set WISC_GEMINI_API_KEY environment variable or Gemini:ApiKey in configuration.");
            }

            var modelUrl = request.Model == "gemini-pro" ? GeminiProUrl : GeminiFlashUrl;
            var url = $"{modelUrl}?key={apiKey}";

            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = new[]
                        {
                            new { text = $"{request.SystemPrompt}\n\n{request.UserPrompt}" }
                        }
                    }
                },
                generationConfig = new
                {
                    temperature = request.Temperature,
                    topP = 0.8,
                    topK = 40,
                    maxOutputTokens = request.MaxTokens,
                    responseMimeType = "application/json",
                    thinkingConfig = new
                    {
                        includeThoughts = false
                    }
                }
            };

            try
            {
                _logger.LogDebug("🚀 Sending request to Gemini API... URL: {Url}", modelUrl);
                
                // Serialize request body manually to control formatting
                var jsonBody = JsonSerializer.Serialize(requestBody, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
                });
                
                _logger.LogDebug("📤 Request body: {Body}", jsonBody);
                
                // Use StringContent with explicit headers (no Origin/Referer)
                using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                
                // Clear any default headers that might cause issues
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                
                // Add timeout (30 seconds) - 503 often means timeout
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                
                var response = await _httpClient.PostAsync(url, content, cts.Token);
                
                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    _logger.LogError("❌ Gemini API error: {StatusCode}\nHeaders: {Headers}\nBody: {Body}", 
                        response.StatusCode, 
                        string.Join(", ", response.Headers.Select(h => $"{h.Key}={string.Join(",", h.Value)}")),
                        errorContent);
                    
                    // Specific handling for 503
                    if (response.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
                    {
                        throw new HttpRequestException($"Gemini API is temporarily unavailable (503). This may be due to: 1) High load, 2) Invalid API key, 3) Model not accessible. Response: {errorContent}");
                    }
                    
                    throw new HttpRequestException($"Gemini API error: {response.StatusCode} - {errorContent}");
                }

                var responseJson = await response.Content.ReadAsStringAsync();
                _logger.LogDebug("📥 Response: {Response}", responseJson);
                return ParseGeminiResponse(responseJson, request.Model ?? "gemini-flash");
            }
            catch (OperationCanceledException ex) when (ex.InnerException is TimeoutException || ex.InnerException is TaskCanceledException)
            {
                _logger.LogError("❌ Gemini API request timed out after 30 seconds");
                throw new HttpRequestException("Gemini API request timed out. The service may be experiencing high load.");
            }
            catch (HttpRequestException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error calling Gemini API");
                throw new HttpRequestException($"Unexpected error: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// تحليل رد Gemini
        /// </summary>
        private LLMChatResponse ParseGeminiResponse(string json, string model)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var candidates = doc.RootElement.GetProperty("candidates");
                var first = candidates[0];
                var content = first.GetProperty("content");
                var parts = content.GetProperty("parts");
                
                // 🔧 Resilient extraction: Find the part with "text" property
                // Ignore thoughtSignature and other non-text parts
                string? text = null;
                foreach (var part in parts.EnumerateArray())
                {
                    if (part.TryGetProperty("text", out var textElement))
                    {
                        text = textElement.GetString();
                        break; // Found the text content
                    }
                }
                
                if (text == null)
                {
                    _logger.LogError("❌ No text part found in Gemini response");
                    throw new InvalidOperationException("No text content in Gemini response");
                }

                // Extract token usage if available
                int inputTokens = 0;
                int outputTokens = 0;
                
                if (doc.RootElement.TryGetProperty("usageMetadata", out var usage))
                {
                    if (usage.TryGetProperty("promptTokenCount", out var promptTokens))
                        inputTokens = promptTokens.GetInt32();
                    if (usage.TryGetProperty("candidatesTokenCount", out var candidatesTokens))
                        outputTokens = candidatesTokens.GetInt32();
                }

                // Clean markdown if present
                text = text?.Trim() ?? "";
                if (text.StartsWith("```"))
                {
                    text = text.Replace("```json", "").Replace("```", "").Trim();
                }

                return new LLMChatResponse
                {
                    Content = text,
                    Model = model,
                    InputTokens = inputTokens,
                    OutputTokens = outputTokens
                };
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "❌ Failed to parse Gemini response: {Json}", json);
                throw;
            }
        }

        /// <summary>
        /// جلب API Key من Environment أو Configuration
        /// </summary>
        private string GetApiKey()
        {
            return Environment.GetEnvironmentVariable("WISC_GEMINI_API_KEY")
                ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY")
                ?? Environment.GetEnvironmentVariable("GOOGLE_API_KEY")
                ?? _configuration["Gemini:ApiKey"]
                ?? string.Empty;
        }

        /// <summary>
        /// التحقق من أن الـ API Key متوفر
        /// </summary>
        public bool IsConfigured()
        {
            return !string.IsNullOrWhiteSpace(GetApiKey());
        }
    }
}
