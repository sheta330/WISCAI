using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Wisc.Mind.DynamicAgents.LLM
{
    // ==================== Intent Classification Models ====================

    /// <summary>
    /// نتيجة تصنيف النية
    /// </summary>
    public class IntentClassificationResult
    {
        public string PrimaryIntent { get; set; }
        public List<DetectedIntent> Intents { get; set; } = new();
        public List<ExtractedEntity> Entities { get; set; } = new();
        public double ConfidenceScore { get; set; }
        public bool RequiresComplexAnalysis { get; set; }
        public string ComplexityReason { get; set; }
        public List<string> RequiredTables { get; set; } = new();
        public List<string> MentionedColumns { get; set; } = new(); // Task 3.2: Extracted column names from query
    }

    /// <summary>
    /// نية مكتشفة
    /// </summary>
    public class DetectedIntent
    {
        public string Type { get; set; }
        public double Confidence { get; set; }
        public string ExtractedText { get; set; }
        public int Priority { get; set; }
    }

    /// <summary>
    /// كيان مستخرج
    /// </summary>
    public class ExtractedEntity
    {
        public string Type { get; set; }
        public string Value { get; set; }
        public string OriginalText { get; set; }
        public double Confidence { get; set; }
        public bool IsResolved { get; set; }
        public string ResolvedId { get; set; }
    }

    // ==================== Interfaces ====================

    /// <summary>
    /// واجهة مصنف النية
    /// Task 3: Now supports dynamic context for database-specific intent mapping
    /// </summary>
    public interface IIntentClassifier
    {
        /// <summary>
        /// Classify intent with default/generic context
        /// </summary>
        Task<IntentClassificationResult> ClassifyAsync(string voiceText, string sessionId = null);

        /// <summary>
        /// Classify intent with dynamic database context (Task 3)
        /// Adapts understanding based on the connected database's metadata
        /// </summary>
        /// <param name="voiceText">User input text</param>
        /// <param name="databaseId">Target database for context-aware classification</param>
        /// <param name="sessionId">Optional session ID</param>
        /// <returns>Intent classification result with database-specific understanding</returns>
        Task<IntentClassificationResult> ClassifyWithContextAsync(string voiceText, Guid databaseId, string sessionId = null);
    }

    /// <summary>
    /// واجهة خدمة تصنيف النية
    /// </summary>
    public interface IIntentClassificationService
    {
        Task<IntentClassificationResult> ClassifyIntentAsync(string userPrompt, string sessionId = null);
    }

    // ==================== AI Processing Results ====================

    /// <summary>
    /// نتيجة معالجة AI
    /// </summary>
    public class AIProcessingResult
    {
        public AIStatus Status { get; set; }
        public string IntentType { get; set; }
        public IntentClassificationResult IntentDetails { get; set; }
        public string Message { get; set; }
        public bool CanProceed { get; set; }
        public bool RequiresUserAction { get; set; }
        public ModelTier UsedModel { get; set; }
        public long ProcessingTimeMs { get; set; }
        public double EstimatedCost { get; set; }
        public AIActionPlan ActionPlan { get; set; }
        public List<SqlQueryInfo> SqlQueries { get; set; } = new();
        public ValidationInfo ValidationResult { get; set; }
    }

    /// <summary>
    /// خطة عمل AI
    /// </summary>
    public class AIActionPlan
    {
        public string PlanId { get; set; }
        public string Description { get; set; }
        public List<AIActionStep> Steps { get; set; } = new();
        public bool RequiresApproval { get; set; }
        public string ApprovalReason { get; set; }
        public decimal TotalPrice { get; set; }
    }

    /// <summary>
    /// خطوة عمل AI
    /// </summary>
    public class AIActionStep
    {
        public int Sequence { get; set; }
        public string Description { get; set; }
        public string ActionType { get; set; }
        public Dictionary<string, object> Parameters { get; set; } = new();
    }

    /// <summary>
    /// نتيجة فحص الصحة
    /// </summary>
    public class HealthCheckResult
    {
        public bool IsHealthy { get; set; }
        public string IntentClassifierStatus { get; set; }
        public string ErrorMessage { get; set; }
        public DateTime LastChecked { get; set; }
        public double AverageResponseTime { get; set; }
    }

    /// <summary>
    /// طلب إدخال صوتي
    /// </summary>
    public class VoiceInputRequest
    {
        public string VoiceText { get; set; }
        public string SessionId { get; set; }
        public string UserId { get; set; }
        public string TenantId { get; set; }
        public string PreferredLanguage { get; set; } = "ar";
    }

    /// <summary>
    /// نتيجة SmartCall
    /// </summary>
    public class SmartCallResult
    {
        public string Type { get; set; }
        public string Message { get; set; }
        public string ActionTaken { get; set; }
        public object Data { get; set; }
        public string SessionId { get; set; }
        public bool RequiresConfirmation { get; set; }
        public string ConfirmationId { get; set; }
        public List<SuggestedAction> SuggestedActions { get; set; } = new();
    }

    /// <summary>
    /// SQL Query Info
    /// </summary>
    public class SqlQueryInfo
    {
        public string Query { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = "pending"; // pending, confirmed, executed, error
    }

    /// <summary>
    /// Validation Info
    /// </summary>
    public class ValidationInfo
    {
        public bool IsValid { get; set; }
        public bool CanProceed { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public List<string> SuggestedActions { get; set; } = new();
    }

    /// <summary>
    /// اقتراح عمل
    /// </summary>
    public class SuggestedAction
    {
        public string Action { get; set; }
        public string Label { get; set; }
        public string Id { get; set; }
    }

    /// <summary>
    /// رسالة محادثة
    /// </summary>
    public class ConversationMessage
    {
        public string Role { get; set; }
        public string Content { get; set; }
        public string ActionType { get; set; }
        public string Timestamp { get; set; }
    }

    // ==================== Enums ====================

    /// <summary>
    /// حالة AI
    /// </summary>
    public enum AIStatus
    {
        Success,
        Error,
        Fallback,
        RequiresClarification
    }

    /// <summary>
    /// مستوى الموديل
    /// </summary>
    public enum ModelTier
    {
        Lightweight,  // Flash - سريع ورخيص
        Complex       // Pro - قوي وأغلى
    }

    // ==================== Custom Exceptions ====================

    public class AIConfigurationException : Exception
    {
        public AIConfigurationException(string message) : base(message) { }
    }

    public class AIApiException : Exception
    {
        public AIApiException(string message) : base(message) { }
    }

    public class AIValidationException : Exception
    {
        public AIValidationException(string message) : base(message) { }
    }

    public class AIUnavailableException : Exception
    {
        public AIUnavailableException(string message) : base(message) { }
    }
}
