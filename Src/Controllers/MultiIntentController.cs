using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.ComponentModel.DataAnnotations;
using Wisc.Mind.DynamicAgents.Core;
using Wisc.Mind.DynamicAgents.LLM;

namespace Wisc.Mind.API.Controllers
{
    /// <summary>
    /// Multi-Intent API Controller - المدخل الرئيسي للنظام
    /// بيستقبل الكلام العربي ويوزعه على الوكلاء المناسبين
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class MultiIntentController : ControllerBase
    {
        private readonly DynamicAgentOrchestrator _orchestrator;
        private readonly IAIOrchestrationService _aiOrchestration;
        private readonly ILogger<MultiIntentController> _logger;

        public MultiIntentController(
            DynamicAgentOrchestrator orchestrator,
            IAIOrchestrationService aiOrchestration,
            ILogger<MultiIntentController> logger)
        {
            _orchestrator = orchestrator;
            _aiOrchestration = aiOrchestration;
            _logger = logger;
        }

        /// <summary>
        /// معالجة طلب متعدد النيات من الكلام العربي
        /// </summary>
        /// <param name="request">طلب المستخدم بالكلام العربي</param>
        /// <returns>نتيجة معالجة الوكلاء</returns>
        [HttpPost("process")]
        [ProducesResponseType(typeof(MultiIntentResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> ProcessSpeech([FromBody] MultiIntentRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Speech))
            {
                return BadRequest(new ErrorResponse
                {
                    Error = "SPEECH_REQUIRED",
                    Message = "Speech input is required"
                });
            }

            var sessionId = request.SessionId ?? Guid.NewGuid();
            _logger.LogInformation("🎤 Processing speech. Session: {SessionId}, Speech: {Speech}",
                sessionId, request.Speech);

            try
            {
                // Method 1: Use Dynamic Agent Orchestrator (new system)
                if (request.UseDynamicOrchestrator)
                {
                    var agentRequest = new AgentRequest
                    {
                        SessionId = sessionId,
                        UserSpeech = request.Speech,
                        Intent = request.IntentHint,
                        Parameters = request.Parameters ?? new Dictionary<string, object>(),
                        Metadata = request.Metadata ?? new Dictionary<string, object>()
                    };

                    var result = await _orchestrator.RunAsync(agentRequest);
                    return Ok(MapToResponse(result));
                }

                // Method 2: Use AI Orchestration Service (legacy with model selection)
                var voiceRequest = new VoiceInputRequest
                {
                    SessionId = sessionId.ToString(),
                    UserId = request.UserId ?? "anonymous",
                    VoiceText = request.Speech,
                    TenantId = request.TenantId ?? "default"
                };

                var aiResult = await _aiOrchestration.ProcessVoiceInputAsync(voiceRequest);
                return Ok(MapToResponse(aiResult));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error processing speech. Session: {SessionId}", sessionId);
                return StatusCode(500, new ErrorResponse
                {
                    Error = "PROCESSING_ERROR",
                    Message = "An error occurred while processing your request",
                    Details = ex.Message
                });
            }
        }

        /// <summary>
        /// تحليل النية فقط (بدون تنفيذ)
        /// </summary>
        [HttpPost("analyze")]
        [EnableRateLimiting("llm")]
        [ProducesResponseType(typeof(AnalysisResponse), StatusCodes.Status200OK)]
        public async Task<IActionResult> AnalyzeIntent([FromBody] AnalyzeRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Speech))
            {
                return BadRequest(new ErrorResponse { Error = "SPEECH_REQUIRED", Message = "Speech is required" });
            }

            var agentRequest = new AgentRequest
            {
                SessionId = request.SessionId ?? Guid.NewGuid(),
                UserSpeech = request.Speech
            };

            var plan = await _orchestrator.AnalyzeRequestAsync(agentRequest);

            return Ok(new AnalysisResponse
            {
                Success = plan.Success,
                SessionId = plan.Request?.SessionId ?? Guid.NewGuid(),
                DetectedIntents = plan.SelectedAgents?.Select(a => new DetectedIntent
                {
                    AgentId = a.AgentId,
                    DisplayName = a.DisplayName,
                    Confidence = a.ConfidenceScore,
                    Dependencies = a.RequiredDependencies
                }).ToList() ?? new List<DetectedIntent>(),
                ExecutionSteps = plan.ExecutionPlan?.Count ?? 0,
                Error = plan.ErrorMessage
            });
        }

        /// <summary>
        /// صحة النظام
        /// </summary>
        [HttpGet("health")]
        [ProducesResponseType(typeof(SystemHealthResponse), StatusCodes.Status200OK)]
        public async Task<IActionResult> HealthCheck()
        {
            var health = await _aiOrchestration.HealthCheckAsync();

            return Ok(new SystemHealthResponse
            {
                Status = health.IsHealthy ? "healthy" : "unhealthy",
                Services = new Dictionary<string, string>
                {
                    { "orchestrator", "healthy" },
                    { "ai_service", health.IsHealthy ? "healthy" : "unhealthy" }
                },
                Timestamp = DateTime.UtcNow
            });
        }

        // ==================== Private Helpers ====================

        private MultiIntentResponse MapToResponse(OrchestrationResult result)
        {
            return new MultiIntentResponse
            {
                Success = result.Success,
                SessionId = result.SessionId,
                ExecutionTimeMs = result.ExecutionTimeMs,
                AgentsExecuted = result.AgentsExecuted,

                Intents = ExtractIntents(result),
                Entities = ExtractEntities(result),
                Drafts = ExtractDrafts(result),
                SqlQueries = ExtractSqlQueries(result),
                Validation = ExtractValidation(result),

                ConfirmationRequired = result.Results.Any(r =>
                    r.Output.ContainsKey("confirmation_required") &&
                    (bool)r.Output["confirmation_required"]),

                Error = result.ErrorMessage,
                ExecutionLog = result.Context?.ExecutionLog ?? new List<string>()
            };
        }

        private MultiIntentResponse MapToResponse(AIProcessingResult result)
        {
            return new MultiIntentResponse
            {
                Success = result.Status == AIStatus.Success,
                SessionId = Guid.NewGuid(),
                ExecutionTimeMs = result.ProcessingTimeMs,
                AgentsExecuted = result.ActionPlan?.Steps?.Count ?? 0,

                Intents = result.IntentDetails?.Intents?.Select(i => new IntentInfo
                {
                    Type = i.Type,
                    Confidence = i.Confidence,
                    Priority = i.Priority
                }).ToList() ?? new List<IntentInfo>(),
                Entities = new EntityInfo(),
                Drafts = new DraftsInfo(),
                SqlQueries = result.SqlQueries?.Select(sq => new SqlQueryInfo
                {
                    Query = sq.Query,
                    Description = sq.Description,
                    Status = sq.Status
                }).ToList() ?? new List<SqlQueryInfo>(),
                Validation = result.ValidationResult != null
                    ? new ValidationInfo
                    {
                        IsValid = result.ValidationResult.IsValid,
                        CanProceed = result.ValidationResult.CanProceed,
                        Errors = result.ValidationResult.Errors,
                        Warnings = result.ValidationResult.Warnings,
                        SuggestedActions = result.ValidationResult.SuggestedActions
                    }
                    : null,

                ConfirmationRequired = result.RequiresUserAction,
                ClarificationQuestions = new List<string>(),

                Error = result.Status == AIStatus.Error ? result.Message : null,
                ExecutionLog = new List<string>()
            };
        }

        private List<IntentInfo> ExtractIntents(OrchestrationResult result)
        {
            var intents = new List<IntentInfo>();

            // Look for intent analyzer results
            var intentResult = result.Results.FirstOrDefault(r => r.AgentId.Contains("intent"));
            if (intentResult?.Output != null)
            {
                if (intentResult.Output.TryGetValue("intents", out var intentsObj))
                {
                    // Parse intents from output
                }
            }

            return intents;
        }

        private EntityInfo ExtractEntities(OrchestrationResult result)
        {
            var entityResult = result.Results.FirstOrDefault(r => r.AgentId.Contains("entity"));
            if (entityResult?.Output == null) return new EntityInfo();

            return new EntityInfo
            {
                Contacts = ExtractFromOutput<List<ContactInfo>>(entityResult.Output, "contacts"),
                Products = ExtractFromOutput<List<ProductInfo>>(entityResult.Output, "products"),
                Amounts = ExtractFromOutput<List<AmountInfo>>(entityResult.Output, "amounts"),
                Dates = ExtractFromOutput<List<DateInfo>>(entityResult.Output, "dates")
            };
        }

        private DraftsInfo ExtractDrafts(OrchestrationResult result)
        {
            var drafts = new DraftsInfo();

            foreach (var agentResult in result.Results)
            {
                if (agentResult.Output == null) continue;

                // Loan draft
                if (agentResult.AgentId.Contains("loan") &&
                    agentResult.Output.TryGetValue("loan_data", out var loanData))
                {
                    drafts.Loan = System.Text.Json.JsonSerializer.Deserialize<LoanDraft>(
                        System.Text.Json.JsonSerializer.Serialize(loanData));
                }

                // Invoice draft
                if (agentResult.AgentId.Contains("invoice") &&
                    agentResult.Output.TryGetValue("invoice_data", out var invoiceData))
                {
                    drafts.Invoice = System.Text.Json.JsonSerializer.Deserialize<InvoiceDraft>(
                        System.Text.Json.JsonSerializer.Serialize(invoiceData));
                }
            }

            return drafts;
        }

        private List<SqlQueryInfo> ExtractSqlQueries(OrchestrationResult result)
        {
            var queries = new List<SqlQueryInfo>();

            var sqlResult = result.Results.FirstOrDefault(r =>
                r.AgentId.Contains("sql") || r.AgentId.Contains("query"));

            if (sqlResult?.Output != null &&
                sqlResult.Output.TryGetValue("sql_queries", out var queriesObj))
            {
                // Parse SQL queries
            }

            return queries;
        }

        private ValidationInfo ExtractValidation(OrchestrationResult result)
        {
            var validationResult = result.Results.FirstOrDefault(r => r.AgentId.Contains("valid"));
            if (validationResult?.Output == null) return null;

            return new ValidationInfo
            {
                IsValid = ExtractFromOutput<bool>(validationResult.Output, "is_valid"),
                CanProceed = ExtractFromOutput<bool>(validationResult.Output, "can_proceed"),
                Errors = ExtractFromOutput<List<string>>(validationResult.Output, "errors") ?? new List<string>(),
                Warnings = ExtractFromOutput<List<string>>(validationResult.Output, "warnings") ?? new List<string>()
            };
        }

        private T ExtractFromOutput<T>(Dictionary<string, object> output, string key)
        {
            if (output.TryGetValue(key, out var value))
            {
                try
                {
                    return (T)Convert.ChangeType(value, typeof(T));
                }
                catch { }
            }
            return default;
        }
    }

    // ==================== Request Models ====================

    public class MultiIntentRequest
    {
        [Required]
        public string Speech { get; set; } = string.Empty;
        public Guid? SessionId { get; set; }
        public string? UserId { get; set; }
        public string? TenantId { get; set; }
        public string? IntentHint { get; set; }
        public Dictionary<string, object>? Parameters { get; set; }
        public Dictionary<string, object>? Metadata { get; set; }
        public Dictionary<string, object>? Context { get; set; }
        public bool UseDynamicOrchestrator { get; set; } = true;
    }

    public class AnalyzeRequest
    {
        [Required]
        public string Speech { get; set; } = string.Empty;
        public Guid? SessionId { get; set; }
    }

    // ==================== Response Models ====================

    public class MultiIntentResponse
    {
        public bool Success { get; set; }
        public Guid SessionId { get; set; }
        public long ExecutionTimeMs { get; set; }
        public int AgentsExecuted { get; set; }

        public List<IntentInfo> Intents { get; set; } = new();
        public EntityInfo Entities { get; set; } = new();
        public DraftsInfo Drafts { get; set; } = new();
        public List<SqlQueryInfo> SqlQueries { get; set; } = new();
        public ValidationInfo? Validation { get; set; }

        public bool ConfirmationRequired { get; set; }
        public List<string>? ClarificationQuestions { get; set; }

        public string? Error { get; set; }
        public List<string> ExecutionLog { get; set; } = new();
    }

    public class AnalysisResponse
    {
        public bool Success { get; set; }
        public Guid SessionId { get; set; }
        public List<DetectedIntent> DetectedIntents { get; set; } = new();
        public int ExecutionSteps { get; set; }
        public string? Error { get; set; }
    }

    public class SystemHealthResponse
    {
        public string Status { get; set; } = "unknown";
        public Dictionary<string, string> Services { get; set; } = new();
        public DateTime Timestamp { get; set; }
    }

    public class ErrorResponse
    {
        public string Error { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? Details { get; set; }
    }

    // ==================== Nested Models ====================

    public class IntentInfo
    {
        public string Type { get; set; } = string.Empty;
        public int Priority { get; set; }
        public double Confidence { get; set; }
    }

    public class DetectedIntent
    {
        public string AgentId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public double Confidence { get; set; }
        public List<string> Dependencies { get; set; } = new();
    }

    public class EntityInfo
    {
        public List<ContactInfo> Contacts { get; set; } = new();
        public List<ProductInfo> Products { get; set; } = new();
        public List<AmountInfo> Amounts { get; set; } = new();
        public List<DateInfo> Dates { get; set; } = new();
    }

    public class ContactInfo
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsMatched { get; set; }
    }

    public class ProductInfo
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Quantity { get; set; }
    }

    public class AmountInfo
    {
        public decimal Value { get; set; }
        public string Type { get; set; } = string.Empty;
    }

    public class DateInfo
    {
        public DateTime Value { get; set; }
        public string Type { get; set; } = string.Empty;
    }

    public class DraftsInfo
    {
        public LoanDraft? Loan { get; set; }
        public InvoiceDraft? Invoice { get; set; }
        public List<AlertDraft>? Alerts { get; set; }
    }

    public class LoanDraft
    {
        public decimal Principal { get; set; }
        public decimal? InterestRate { get; set; }
        public int? Installments { get; set; }
        public string? ContactId { get; set; }
        public DateTime? DueDate { get; set; }
    }

    public class InvoiceDraft
    {
        public string? ContactId { get; set; }
        public List<InvoiceItemDraft> Items { get; set; } = new();
        public decimal Total { get; set; }
    }

    public class InvoiceItemDraft
    {
        public string ProductId { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal LineTotal { get; set; }
    }

    public class AlertDraft
    {
        public string Type { get; set; } = string.Empty;
        public string Trigger { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    public class SqlQueryInfo
    {
        public string Query { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = "pending"; // pending, confirmed, executed, error
    }

    public class ValidationInfo
    {
        public bool IsValid { get; set; }
        public bool CanProceed { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public List<string> SuggestedActions { get; set; } = new();
    }
}
