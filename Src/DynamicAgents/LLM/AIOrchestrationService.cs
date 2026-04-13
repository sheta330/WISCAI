using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Wisc.Mind.DynamicAgents.LLM
{
    /// <summary>
    /// واجهة خدمة تنظيم AI
    /// </summary>
    public interface IAIOrchestrationService
    {
        Task<AIProcessingResult> ProcessVoiceInputAsync(VoiceInputRequest request);
        Task<HealthCheckResult> HealthCheckAsync();
    }

    /// <summary>
    /// واجهة معالج الفallback
    /// </summary>
    public interface IFallbackHandler
    {
        Task<AIProcessingResult> HandleConfigurationErrorAsync(string message);
        Task<AIProcessingResult> HandleApiErrorAsync(string code, string message);
        Task<AIProcessingResult> HandleValidationErrorAsync(string voiceText);
        Task<AIProcessingResult> HandleServiceUnavailableAsync();
        Task<AIProcessingResult> HandleUnknownErrorAsync(string message);
    }

    /// <summary>
    /// خدمة تنظيم AI - العقل المدبر للـ WISC
    /// Phase 1: Intent Classification (Flash)
    /// Phase 3: Model Selection (Gatekeeper)
    /// </summary>
    public class AIOrchestrationService : IAIOrchestrationService
    {
        private readonly IIntentClassifier _intentClassifier;
        private readonly IFallbackHandler _fallbackHandler;
        private readonly ILogger<AIOrchestrationService> _logger;

        // النيات المعقدة اللي تحتاج Pro model
        private readonly HashSet<string> _complexIntents = new(StringComparer.OrdinalIgnoreCase)
        {
            "TRANSACTION_WRITE",
            "COMPLEX_REPORT",
            "LOAN_CALCULATION",
            "LOAN_ADVANCE",
            "LOAN_REPAYMENT",
            "EXCHANGE",
            "RETURN",
            "SALE",
            "PURCHASE",
            "MULTI_STEP"
        };

        // النيات البسيطة اللي تشتغل على Flash
        private readonly HashSet<string> _simpleIntents = new(StringComparer.OrdinalIgnoreCase)
        {
            "GENERAL_GREETING",
            "SIMPLE_QUERY",
            "STATUS_CHECK",
            "INVENTORY_QUERY"
        };

        public AIOrchestrationService(
            IIntentClassifier intentClassifier,
            IFallbackHandler fallbackHandler,
            ILogger<AIOrchestrationService> logger)
        {
            _intentClassifier = intentClassifier;
            _fallbackHandler = fallbackHandler;
            _logger = logger;
        }

        /// <summary>
        /// معالجة الإدخال الصوتي - Pipeline رئيسي
        /// </summary>
        public async Task<AIProcessingResult> ProcessVoiceInputAsync(VoiceInputRequest request)
        {
            var stopwatch = Stopwatch.StartNew();
            _logger.LogInformation("🎤 Processing voice input. Session: {SessionId}, User: {UserId}",
                request.SessionId, request.UserId);

            try
            {
                // ========== Phase 1: تصنيف النية بـ Gemini Flash ==========
                _logger.LogDebug("🔍 Phase 1: Intent Classification with Gemini Flash");

                IntentClassificationResult intent;
                try
                {
                    intent = await _intentClassifier.ClassifyAsync(request.VoiceText, request.SessionId);
                }
                catch (AIConfigurationException ex)
                {
                    _logger.LogError(ex, "❌ Configuration error during intent classification");
                    return await _fallbackHandler.HandleConfigurationErrorAsync(ex.Message);
                }
                catch (AIApiException ex)
                {
                    _logger.LogError(ex, "❌ API error during intent classification");
                    return await _fallbackHandler.HandleApiErrorAsync("INTENT_API_ERROR", ex.Message);
                }
                catch (AIValidationException ex)
                {
                    _logger.LogWarning(ex, "⚠️ Validation error during intent classification");
                    return await _fallbackHandler.HandleValidationErrorAsync(request.VoiceText);
                }
                catch (AIUnavailableException)
                {
                    return await _fallbackHandler.HandleServiceUnavailableAsync();
                }

                // ========== Phase 3: اختيار مستوى الموديل (Gatekeeper) ==========
                _logger.LogDebug("🎯 Phase 3: Model Tier Selection based on intent complexity");

                var selectedModel = SelectModelTier(intent);

                _logger.LogInformation(
                    "✅ Intent: {Intent} (Confidence: {Confidence:P0}), Model: {Model}, Complex: {IsComplex}",
                    intent.PrimaryIntent,
                    intent.ConfidenceScore,
                    selectedModel,
                    intent.RequiresComplexAnalysis);

                // بناء نتيجة النجاح
                stopwatch.Stop();

                var result = new AIProcessingResult
                {
                    Status = AIStatus.Success,
                    IntentType = intent.PrimaryIntent,
                    IntentDetails = intent,
                    Message = $"Intent classified as {intent.PrimaryIntent} with {intent.ConfidenceScore:P0} confidence",
                    CanProceed = true,
                    RequiresUserAction = false,
                    UsedModel = selectedModel,
                    ProcessingTimeMs = stopwatch.ElapsedMilliseconds,
                    EstimatedCost = CalculateCost(selectedModel, intent)
                };

                // لو معقد، نحتاج Pro Model
                if (selectedModel == ModelTier.Complex)
                {
                    result.Message += " - Complex scenario flagged for Pro model processing";
                    result.ActionPlan = new AIActionPlan
                    {
                        PlanId = Guid.NewGuid().ToString(),
                        Description = "Complex processing required",
                        RequiresApproval = true,
                        ApprovalReason = $"{intent.PrimaryIntent} requires complex analysis and verification"
                    };
                }

                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error in orchestration");
                stopwatch.Stop();

                var fallback = await _fallbackHandler.HandleUnknownErrorAsync(ex.Message);
                fallback.ProcessingTimeMs = stopwatch.ElapsedMilliseconds;
                return fallback;
            }
        }

        /// <summary>
        /// اختيار مستوى الموديل - Gatekeeper Logic
        /// </summary>
        private ModelTier SelectModelTier(IntentClassificationResult intent)
        {
            // Rule 1: علمية معقدة
            if (intent.RequiresComplexAnalysis)
            {
                _logger.LogDebug("🎯 Model selection: Complex flag is true -> Pro");
                return ModelTier.Complex;
            }

            // Rule 2: نوع النية معقد
            if (_complexIntents.Contains(intent.PrimaryIntent))
            {
                _logger.LogDebug("🎯 Model selection: Intent {Intent} is complex -> Pro", intent.PrimaryIntent);
                return ModelTier.Complex;
            }

            // Rule 3: Confidence منخفض
            if (intent.ConfidenceScore < 0.7)
            {
                _logger.LogDebug("🎯 Model selection: Low confidence ({Confidence}) -> Pro", intent.ConfidenceScore);
                return ModelTier.Complex;
            }

            // Rule 4: كذا جدول مطلوب
            if (intent.RequiredTables?.Count > 2)
            {
                _logger.LogDebug("🎯 Model selection: Multiple tables ({Count}) -> Pro", intent.RequiredTables.Count);
                return ModelTier.Complex;
            }

            // Rule 5: نية بسيطة
            if (_simpleIntents.Contains(intent.PrimaryIntent))
            {
                _logger.LogDebug("🎯 Model selection: Intent {Intent} is simple -> Flash", intent.PrimaryIntent);
                return ModelTier.Lightweight;
            }

            // Rule 6: كيانات كتير
            if (intent.Entities?.Count > 2)
            {
                _logger.LogDebug("🎯 Model selection: Multiple entities ({Count}) -> Pro", intent.Entities.Count);
                return ModelTier.Complex;
            }

            // Default: Flash
            _logger.LogDebug("🎯 Model selection: Default -> Flash");
            return ModelTier.Lightweight;
        }

        /// <summary>
        /// حساب التكلفة التقديرية
        /// </summary>
        private double CalculateCost(ModelTier model, IntentClassificationResult intent)
        {
            return model switch
            {
                ModelTier.Lightweight => 0.0005,  // Flash
                ModelTier.Complex => 0.015,       // Pro
                _ => 0.0005
            };
        }

        /// <summary>
        /// فحص صحة الخدمة
        /// </summary>
        public async Task<HealthCheckResult> HealthCheckAsync()
        {
            try
            {
                var testResult = await _intentClassifier.ClassifyAsync("hello");

                return new HealthCheckResult
                {
                    IsHealthy = true,
                    IntentClassifierStatus = "Operational",
                    LastChecked = DateTime.UtcNow,
                    AverageResponseTime = 0
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Health check failed");

                return new HealthCheckResult
                {
                    IsHealthy = false,
                    IntentClassifierStatus = "Degraded",
                    ErrorMessage = ex.Message,
                    LastChecked = DateTime.UtcNow
                };
            }
        }
    }

    /// <summary>
    /// معالج الفallback الافتراضي
    /// </summary>
    public class DefaultFallbackHandler : IFallbackHandler
    {
        private readonly ILogger<DefaultFallbackHandler> _logger;

        public DefaultFallbackHandler(ILogger<DefaultFallbackHandler> logger)
        {
            _logger = logger;
        }

        public Task<AIProcessingResult> HandleConfigurationErrorAsync(string message)
        {
            _logger.LogWarning("⚠️ Configuration error fallback triggered: {Message}", message);
            return Task.FromResult(new AIProcessingResult
            {
                Status = AIStatus.Error,
                IntentType = "CONFIGURATION_ERROR",
                Message = "System not properly configured. Please contact support.",
                CanProceed = false,
                RequiresUserAction = true,
                UsedModel = ModelTier.Lightweight
            });
        }

        public Task<AIProcessingResult> HandleApiErrorAsync(string code, string message)
        {
            _logger.LogWarning("⚠️ API error fallback triggered: {Code} - {Message}", code, message);
            return Task.FromResult(new AIProcessingResult
            {
                Status = AIStatus.Error,
                IntentType = "API_ERROR",
                Message = "AI service temporarily unavailable. Please try again in a moment.",
                CanProceed = false,
                RequiresUserAction = true,
                UsedModel = ModelTier.Lightweight
            });
        }

        public Task<AIProcessingResult> HandleValidationErrorAsync(string voiceText)
        {
            _logger.LogWarning("⚠️ Validation error fallback triggered for: {Text}", voiceText);
            return Task.FromResult(new AIProcessingResult
            {
                Status = AIStatus.RequiresClarification,
                IntentType = "CLARIFICATION_NEEDED",
                Message = "Could not understand your request clearly. Could you please rephrase?",
                CanProceed = false,
                RequiresUserAction = true,
                UsedModel = ModelTier.Lightweight
            });
        }

        public Task<AIProcessingResult> HandleServiceUnavailableAsync()
        {
            _logger.LogWarning("⚠️ Service unavailable fallback triggered");
            return Task.FromResult(new AIProcessingResult
            {
                Status = AIStatus.Error,
                IntentType = "SERVICE_UNAVAILABLE",
                Message = "AI service is currently unavailable. Please try again later.",
                CanProceed = false,
                RequiresUserAction = true,
                UsedModel = ModelTier.Lightweight
            });
        }

        public Task<AIProcessingResult> HandleUnknownErrorAsync(string message)
        {
            _logger.LogError("❌ Unknown error fallback triggered: {Message}", message);
            return Task.FromResult(new AIProcessingResult
            {
                Status = AIStatus.Error,
                IntentType = "UNKNOWN_ERROR",
                Message = "An unexpected error occurred. Please try again or contact support.",
                CanProceed = false,
                RequiresUserAction = true,
                UsedModel = ModelTier.Lightweight
            });
        }
    }
}
