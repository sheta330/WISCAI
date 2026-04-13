using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Wisc.Mind.DynamicAgents.LLM
{
    /// <summary>
    /// مصنف النية باستخدام Gemini Flash
    /// Task 3: Dynamic intent classification based on database context
    /// </summary>
    public class GeminiIntentClassifier : IIntentClassifier
    {
        private readonly string _apiKey;
        private readonly ILogger<GeminiIntentClassifier> _logger;
        private readonly HttpClient _httpClient;
        private readonly IIntentContextProvider _intentContextProvider;
        private const string GeminiFlashUrl = "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-latest:generateContent";

        public GeminiIntentClassifier(
            IConfiguration configuration,
            ILogger<GeminiIntentClassifier> logger,
            HttpClient httpClient,
            IIntentContextProvider intentContextProvider)
        {
            _apiKey = configuration["Gemini:ApiKey"] ?? string.Empty;
            _logger = logger;
            _httpClient = httpClient;
            _intentContextProvider = intentContextProvider;
        }

        /// <summary>
        /// Classify intent with default static context (backward compatibility)
        /// </summary>
        public async Task<IntentClassificationResult> ClassifyAsync(string voiceText, string sessionId = null)
        {
            return await ClassifyInternalAsync(voiceText, BuildDefaultSystemPrompt(), sessionId);
        }

        /// <summary>
        /// Task 3: Classify intent with dynamic database context
        /// Adapts understanding based on the connected database's metadata
        /// </summary>
        public async Task<IntentClassificationResult> ClassifyWithContextAsync(string voiceText, Guid databaseId, string sessionId = null)
        {
            _logger.LogInformation(
                "🧠 Dynamic intent classification | Database: {DatabaseId} | Query: '{Query}'",
                databaseId, voiceText);

            // Build dynamic system prompt based on database context
            var dynamicPrompt = await _intentContextProvider.BuildDynamicSystemPromptAsync(databaseId);

            return await ClassifyInternalAsync(voiceText, dynamicPrompt, sessionId);
        }

        private async Task<IntentClassificationResult> ClassifyInternalAsync(string voiceText, string systemPrompt, string sessionId)
        {
            if (string.IsNullOrWhiteSpace(_apiKey))
            {
                _logger.LogError("❌ Gemini API Key not configured");
                throw new AIConfigurationException("Gemini API Key is missing");
            }

            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = new[]
                        {
                            new { text = $"{systemPrompt}\n\nUser Input: \"{voiceText}\"\n\nRespond ONLY with valid JSON:" }
                        }
                    }
                },
                generationConfig = new
                {
                    temperature = 0.1,
                    topP = 0.8,
                    topK = 40,
                    maxOutputTokens = 2000,
                    responseMimeType = "application/json",
                    thinkingConfig = new
                    {
                        includeThoughts = false
                    }
                }
            };

            try
            {
                var url = $"{GeminiFlashUrl}?key={_apiKey}";
                var response = await _httpClient.PostAsJsonAsync(url, requestBody);

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    _logger.LogError("❌ Gemini API error: {StatusCode} - {Error}", response.StatusCode, errorContent);
                    throw new AIApiException($"Gemini API error: {response.StatusCode}");
                }

                var responseJson = await response.Content.ReadAsStringAsync();
                var result = ParseResponse(responseJson);

                _logger.LogInformation(
                    "✅ Intent classified: {Intent} (Confidence: {Confidence:F2}, Entities: {Entities}, Tables: {Tables}, Columns: {Columns})",
                    result.PrimaryIntent,
                    result.ConfidenceScore,
                    result.Entities?.Count ?? 0,
                    string.Join(",", result.RequiredTables ?? new List<string>()),
                    string.Join(",", result.MentionedColumns ?? new List<string>()));

                return result;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "❌ Network error calling Gemini API");
                throw new AIUnavailableException("Network error connecting to AI service");
            }
        }

        /// <summary>
        /// Build default system prompt with domain-agnostic intents
        /// Task 3: Now includes GENERIC_ANALYTICS as the default fallback
        /// </summary>
        private string BuildDefaultSystemPrompt()
        {
            return """
You are a precise Intent Classifier for a Universal AI-Analytics System.

TASK: Analyze user voice input and return STRICT JSON with intent classification and required database tables.

VALID INTENTS:
- GENERAL_GREETING: Hello, hi, welcome messages, greetings
- GENERIC_ANALYTICS: DEFAULT fallback for general data analysis, reports, and queries (use this when no specific intent matches)
- SCHEMA_QUERY: Query about database structure, tables, or columns
- SIMPLE_QUERY: Look up info, check records, find data ("show me today's records")
- COMPLEX_REPORT: Multi-table reports, analytics, aggregations
- TRANSACTION_WRITE: Any data modification (INSERT, UPDATE, DELETE)
- UNKNOWN: Cannot determine intent

IMPORTANT RULES:
1. DEFAULT TO GENERIC_ANALYTICS if the query doesn't match a specific business action
2. GENERIC_ANALYTICS is the safe fallback for schema-driven analysis
3. Confidence must be 0.0 to 1.0
4. Set RequiresComplexAnalysis=true for: TRANSACTION_WRITE, COMPLEX_REPORT, multi-table operations
5. Always extract entities: CONTACT (name), PRODUCT (item), AMOUNT (number), DATE, QUANTITY
6. ALSO extract any column names mentioned in the query
7. For Arabic input, extract original Arabic text in entities
8. Respond ONLY with valid JSON, no markdown
9. For RequiredTables: Use logical/conceptual table names (e.g., "Registers", "Customers", "Orders")
10. The system will match these logical names to physical table names (e.g., "HIST_CONN_REGISTER") using fuzzy matching and table descriptions
11. If user asks in Arabic (e.g., "عدادات"), include the Arabic term in RequiredTables - the system will match against Arabic table descriptions

REQUIRED JSON FORMAT:
{
  "PrimaryIntent": "GENERIC_ANALYTICS",
  "ConfidenceScore": 0.92,
  "RequiredTables": ["Table1", "Table2"],
  "MentionedColumns": ["Column1", "Column2"],
  "Intents": [{"Type": "GENERIC_ANALYTICS", "Confidence": 0.92, "ExtractedText": "query text", "Priority": 1}],
  "Entities": [
    {"Type": "CONTACT", "Value": "name", "OriginalText": "original", "Confidence": 0.92, "IsResolved": false, "ResolvedId": null}
  ],
  "RequiresComplexAnalysis": false,
  "ComplexityReason": "Simple schema-based query"
}
""";
        }

        private IntentClassificationResult ParseResponse(string json)
        {
            try
            {
                _logger.LogDebug("📝 Raw Gemini response: {Json}", json);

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
                    _logger.LogError("❌ No text part found in Gemini response. Parts: {Parts}",
                        string.Join(",", parts.EnumerateArray().Select(p => p.TryGetProperty("thoughtSignature", out _) ? "thought" : "other")));
                }

                _logger.LogDebug("📝 Extracted text from AI: {Text}", text ?? "NULL");

                if (string.IsNullOrWhiteSpace(text))
                {
                    _logger.LogError("❌ AI returned empty text");
                    return CreateFallbackResult();
                }

                // Clean markdown if present
                text = text.Trim();
                if (text.StartsWith("```"))
                {
                    text = text.Replace("```json", "").Replace("```", "").Trim();
                    _logger.LogDebug("🧹 Cleaned markdown from response");
                }

                _logger.LogDebug("📝 Text to deserialize: {Text}", text);

                var result = JsonSerializer.Deserialize<IntentClassificationResult>(text, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (result == null)
                {
                    _logger.LogError("❌ Deserialized result is null");
                    return CreateFallbackResult();
                }

                // Task 3: Default to GENERIC_ANALYTICS instead of UNKNOWN
                if (string.IsNullOrEmpty(result.PrimaryIntent) || result.PrimaryIntent == "UNKNOWN")
                {
                    _logger.LogWarning("⚠️ PrimaryIntent is empty or UNKNOWN, defaulting to GENERIC_ANALYTICS");
                    result.PrimaryIntent = "GENERIC_ANALYTICS";
                }

                // Normalize confidence
                if (result.ConfidenceScore < 0 || result.ConfidenceScore > 1)
                {
                    _logger.LogWarning("⚠️ Invalid confidence: {Confidence}, defaulting to 0.5", result.ConfidenceScore);
                    result.ConfidenceScore = 0.5;
                }

                // Ensure required tables (generic fallback)
                if (result.RequiredTables == null || result.RequiredTables.Count == 0)
                    result.RequiredTables = new List<string>(); // Empty list - will be populated by metadata fetcher

                // Ensure entities list
                if (result.Entities == null)
                    result.Entities = new List<ExtractedEntity>();

                // Ensure mentioned columns list (Task 3.2)
                if (result.MentionedColumns == null)
                    result.MentionedColumns = new List<string>();

                return result;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "❌ Failed to parse AI response. Raw JSON: {Json}", json);
                return CreateFallbackResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error parsing response");
                return CreateFallbackResult();
            }
        }

        /// <summary>
        /// Task 3: Create fallback result with GENERIC_ANALYTICS intent
        /// </summary>
        private IntentClassificationResult CreateFallbackResult()
        {
            return new IntentClassificationResult
            {
                PrimaryIntent = "GENERIC_ANALYTICS",
                Intents = new List<DetectedIntent>
                {
                    new()
                    {
                        Type = "GENERIC_ANALYTICS",
                        Confidence = 0.7,
                        ExtractedText = "fallback",
                        Priority = 1
                    }
                },
                Entities = new List<ExtractedEntity>(),
                MentionedColumns = new List<string>(),
                ConfidenceScore = 0.7,
                RequiresComplexAnalysis = true,
                ComplexityReason = "AI parsing failed, using GENERIC_ANALYTICS for schema-driven analysis",
                RequiredTables = new List<string>() // Empty - metadata fetcher will determine from query
            };
        }
    }
}
