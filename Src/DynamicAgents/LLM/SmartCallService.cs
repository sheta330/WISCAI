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
    /// واجهة خدمة SmartCall
    /// </summary>
    public interface ISmartCallService
    {
        Task<SmartCallResult> ProcessMessageAsync(string message, string sessionId, string userId, string tenantId);
        Task<List<ConversationMessage>> GetConversationHistoryAsync(string sessionId);
        Task ClearConversationHistoryAsync(string sessionId);
    }

    /// <summary>
    /// خدمة SmartCall - نقطة الدخول الرئيسية للـ Voice AI
    /// </summary>
    public class SmartCallService : ISmartCallService
    {
        private readonly IIntentClassifier _intentClassifier;
        private readonly IAIOrchestrationService _aiOrchestration;
        private readonly ILogger<SmartCallService> _logger;
        private readonly IConfiguration _configuration;
        private readonly HttpClient _httpClient;

        private const string GeminiFlashUrl = "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-latest:generateContent";

        public SmartCallService(
            IIntentClassifier intentClassifier,
            IAIOrchestrationService aiOrchestration,
            ILogger<SmartCallService> logger,
            IConfiguration configuration,
            HttpClient httpClient)
        {
            _intentClassifier = intentClassifier;
            _aiOrchestration = aiOrchestration;
            _logger = logger;
            _configuration = configuration;
            _httpClient = httpClient;
        }

        /// <summary>
        /// معالجة رسالة المستخدم
        /// </summary>
        public async Task<SmartCallResult> ProcessMessageAsync(string message, string sessionId, string userId, string tenantId)
        {
            _logger.LogInformation("🎤 Processing SmartCall message: {Message}", message);

            // Step 1: تصنيف النية
            var intent = await _intentClassifier.ClassifyAsync(message, sessionId);

            // Step 2: تحديد نوع العملية
            var actionType = DetermineActionType(intent.PrimaryIntent, message);

            // Step 3: توجيه للمعالج المناسب
            return actionType switch
            {
                "greeting" => await HandleGreetingAsync(message, sessionId),
                "query" => await HandleQueryAsync(intent, message, sessionId, tenantId),
                "execute" => await HandleExecuteAsync(intent, message, sessionId, userId, tenantId),
                "confirm" => await HandleConfirmAsync(message, sessionId),
                "cancel" => await HandleCancelAsync(message, sessionId),
                _ => await HandleGeneralAsync(intent, message, sessionId)
            };
        }

        /// <summary>
        /// تحديد نوع العملية من النية والرسالة
        /// </summary>
        private string DetermineActionType(string intent, string message)
        {
            var lowerMessage = message.ToLower();

            // فحص التأكيد
            if (lowerMessage.Contains("confirm") ||
                lowerMessage.Contains("أكد") ||
                lowerMessage.Contains("تمام") ||
                lowerMessage.Contains("موافق") ||
                lowerMessage.Contains("execute"))
            {
                return "confirm";
            }

            // فحص الإلغاء
            if (lowerMessage.Contains("cancel") ||
                lowerMessage.Contains("حذف") ||
                lowerMessage.Contains("إلغاء") ||
                lowerMessage.Contains("رفض"))
            {
                return "cancel";
            }

            // فحص التحية
            if (intent == "GENERAL_GREETING" ||
                lowerMessage.Contains("مرحبا") ||
                lowerMessage.Contains("السلام") ||
                lowerMessage.Contains("hello") ||
                lowerMessage.Contains("hi"))
            {
                return "greeting";
            }

            // فحص الاستعلام
            if (intent == "SIMPLE_QUERY" ||
                intent == "QUERY" ||
                intent == "INVENTORY_QUERY" ||
                lowerMessage.Contains("show me") ||
                lowerMessage.Contains("عايز أشوف") ||
                lowerMessage.Contains("فين") ||
                lowerMessage.Contains("كم") ||
                lowerMessage.Contains("where") ||
                lowerMessage.Contains("list"))
            {
                return "query";
            }

            // فحص التنفيذ
            if (intent == "SALE" ||
                intent == "PURCHASE" ||
                intent == "RETURN" ||
                intent == "EXCHANGE" ||
                intent == "LOAN_ADVANCE" ||
                intent == "LOAN_REPAYMENT" ||
                intent == "TRANSACTION_WRITE" ||
                intent == "PAYMENT" ||
                intent == "EXPENSE")
            {
                return "execute";
            }

            return "general";
        }

        /// <summary>
        /// معالجة التحية
        /// </summary>
        private async Task<SmartCallResult> HandleGreetingAsync(string message, string sessionId)
        {
            return new SmartCallResult
            {
                Type = "greeting",
                Message = "أهلاً وسهلاً! أنا مساعدك الذكي في نظام WISC. كيف يمكنني مساعدتك اليوم؟ يمكنك أن تطلب مني عرض الفواتير، إنشاء فاتورة جديدة، سجلات سلف، أو أي عملية محاسبية أخرى.",
                ActionTaken = "greeting",
                SessionId = sessionId,
                SuggestedActions = new List<SuggestedAction>
                {
                    new() { Action = "query", Label = "عرض فواتير اليوم", Id = "today_invoices" },
                    new() { Action = "execute", Label = "إنشاء فاتورة جديدة", Id = "new_invoice" },
                    new() { Action = "query", Label = "عرض حركات اليوم", Id = "today_transactions" }
                }
            };
        }

        /// <summary>
        /// معالجة الاستعلام
        /// </summary>
        private async Task<SmartCallResult> HandleQueryAsync(IntentClassificationResult intent, string message, string sessionId, string tenantId)
        {
            var orchestrationResult = await _aiOrchestration.ProcessVoiceInputAsync(new VoiceInputRequest
            {
                VoiceText = message,
                SessionId = sessionId,
                UserId = "smartcall",
                TenantId = tenantId
            });

            string responseMessage;
            object data = null;

            // تخصيص الرد حسب نوع الاستعلام
            if (message.ToLower().Contains("فاتورة") || message.ToLower().Contains("invoice"))
            {
                responseMessage = "جاري البحث عن الفواتير... سيتم عرض النتائج في الواجهة.";
            }
            else if (message.ToLower().Contains("سلف") || message.ToLower().Contains("loan"))
            {
                responseMessage = "جاري البحث عن حركات السلف... سيتم عرض النتائج في الواجهة.";
            }
            else if (message.ToLower().Contains("مخزون") || message.ToLower().Contains("stock"))
            {
                responseMessage = "جاري البحث عن بيانات المخزون... سيتم عرض النتائج في الواجهة.";
            }
            else
            {
                responseMessage = orchestrationResult.Message ?? "تم استلام استفسارك. جاري البحث...";
            }

            return new SmartCallResult
            {
                Type = "query",
                Message = responseMessage,
                ActionTaken = "query_executed",
                Data = data,
                SessionId = sessionId,
                SuggestedActions = new List<SuggestedAction>
                {
                    new() { Action = "view", Label = "عرض التفاصيل", Id = "details" },
                    new() { Action = "execute", Label = "تنفيذ عملية جديدة", Id = "new" }
                }
            };
        }

        /// <summary>
        /// معالجة التنفيذ
        /// </summary>
        private async Task<SmartCallResult> HandleExecuteAsync(IntentClassificationResult intent, string message, string sessionId, string userId, string tenantId)
        {
            var orchestrationResult = await _aiOrchestration.ProcessVoiceInputAsync(new VoiceInputRequest
            {
                VoiceText = message,
                SessionId = sessionId,
                UserId = userId,
                TenantId = tenantId
            });

            // التحقق من وجود خطة عمل
            if (orchestrationResult.ActionPlan != null)
            {
                var plan = orchestrationResult.ActionPlan;
                var requiresConfirmation = plan.RequiresApproval || plan.Steps?.Count > 1;

                var responseMessage = requiresConfirmation
                    ? $"اقترحت النظام العملية التالية: {plan.Description}\n\nهل تريد تأكيد تنفيذ هذه العملية؟"
                    : $"تم تنفيذ: {plan.Description}";

                return new SmartCallResult
                {
                    Type = "execute",
                    Message = responseMessage,
                    ActionTaken = requiresConfirmation ? "pending_confirmation" : "executed",
                    Data = new { planId = plan.PlanId, steps = plan.Steps?.Count ?? 0 },
                    RequiresConfirmation = requiresConfirmation,
                    ConfirmationId = plan.PlanId,
                    SessionId = sessionId,
                    SuggestedActions = requiresConfirmation ? new List<SuggestedAction>
                    {
                        new() { Action = "confirm", Label = "✅ تأكيد التنفيذ", Id = plan.PlanId },
                        new() { Action = "cancel", Label = "❌ إلغاء", Id = plan.PlanId }
                    } : null
                };
            }

            return new SmartCallResult
            {
                Type = "execute",
                Message = "تم معالجة طلبك. هل تريد تأكيد التنفيذ؟",
                ActionTaken = "processed",
                SessionId = sessionId,
                RequiresConfirmation = true,
                SuggestedActions = new List<SuggestedAction>
                {
                    new() { Action = "confirm", Label = "✅ تأكيد", Id = "confirm" },
                    new() { Action = "cancel", Label = "❌ إلغاء", Id = "cancel" }
                }
            };
        }

        /// <summary>
        /// معالجة التأكيد
        /// </summary>
        private async Task<SmartCallResult> HandleConfirmAsync(string message, string sessionId)
        {
            return new SmartCallResult
            {
                Type = "confirm",
                Message = "تم تأكيد العملية وإرسالها للتنفيذ في النظام.",
                ActionTaken = "confirmed",
                SessionId = sessionId,
                SuggestedActions = new List<SuggestedAction>
                {
                    new() { Action = "query", Label = "عرض حركات اليوم", Id = "today" }
                }
            };
        }

        /// <summary>
        /// معالجة الإلغاء
        /// </summary>
        private async Task<SmartCallResult> HandleCancelAsync(string message, string sessionId)
        {
            var id = ExtractIdFromMessage(message);

            return new SmartCallResult
            {
                Type = "cancel",
                Message = string.IsNullOrEmpty(id)
                    ? "تم إلغاء العملية الحالية."
                    : $"تم إلغاء العملية رقم {id}.",
                ActionTaken = "cancelled",
                Data = new { cancelledId = id },
                SessionId = sessionId,
                SuggestedActions = new List<SuggestedAction>
                {
                    new() { Action = "execute", Label = "عملية جديدة", Id = "new" }
                }
            };
        }

        /// <summary>
        /// معالجة عامة
        /// </summary>
        private async Task<SmartCallResult> HandleGeneralAsync(IntentClassificationResult intent, string message, string sessionId)
        {
            var response = await GenerateAIResponseAsync(message, intent);

            return new SmartCallResult
            {
                Type = "general",
                Message = response,
                ActionTaken = "ai_response",
                SessionId = sessionId
            };
        }

        /// <summary>
        /// استخراج ID من الرسالة
        /// </summary>
        private string ExtractIdFromMessage(string message)
        {
            var words = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var word in words)
            {
                if (int.TryParse(word, out _) || Guid.TryParse(word, out _))
                {
                    return word;
                }
            }
            return null;
        }

        /// <summary>
        /// توليد رد AI محادثة
        /// </summary>
        private async Task<string> GenerateAIResponseAsync(string message, IntentClassificationResult intent)
        {
            try
            {
                var apiKey = GetApiKey();
                if (string.IsNullOrEmpty(apiKey))
                {
                    return "أنا هنا للمساعدة! يمكنك سؤالي عن الفواتير أو طلب عمليات محاسبية.";
                }

                var requestBody = new
                {
                    contents = new[]
                    {
                        new
                        {
                            parts = new[]
                            {
                                new { text = $"User message: {message}\nDetected intent: {intent.PrimaryIntent}\n\nRespond in Arabic (Egyptian dialect) with a helpful, conversational tone. Keep it brief (1-2 sentences)." }
                            }
                        }
                    },
                    generationConfig = new
                    {
                        temperature = 0.3,
                        maxOutputTokens = 150
                    }
                };

                var url = $"{GeminiFlashUrl}?key={apiKey}";
                var response = await _httpClient.PostAsJsonAsync(url, requestBody);
                var content = await response.Content.ReadAsStringAsync();

                using var doc = JsonDocument.Parse(content);
                var text = doc.RootElement.GetProperty("candidates")[0]
                    .GetProperty("content").GetProperty("parts")[0]
                    .GetProperty("text").GetString();

                return text ?? "أنا هنا للمساعدة!";
            }
            catch
            {
                return "أنا هنا للمساعدة! يمكنك سؤالي عن الفواتير أو طلب عمليات محاسبية.";
            }
        }

        /// <summary>
        /// جلب API Key
        /// </summary>
        private string GetApiKey()
        {
            return Environment.GetEnvironmentVariable("WISC_GEMINI_API_KEY")
                ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY")
                ?? _configuration["Gemini:ApiKey"]
                ?? string.Empty;
        }

        /// <summary>
        /// جلب تاريخ المحادثة
        /// </summary>
        public async Task<List<ConversationMessage>> GetConversationHistoryAsync(string sessionId)
        {
            // TODO: Implement with actual session storage
            return new List<ConversationMessage>();
        }

        /// <summary>
        /// مسح تاريخ المحادثة
        /// </summary>
        public async Task ClearConversationHistoryAsync(string sessionId)
        {
            // TODO: Implement with actual session storage
        }
    }
}
