using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.Managers;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;

namespace Wisc.Mind.API.Controllers
{
    /// <summary>
    /// [DEPRECATED] Manager System API Controller - Migrated to RAG Engine
    /// All endpoints now redirect to SmartQueryController which uses RagOrchestrator
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [Obsolete("Use SmartQueryController with RAG Engine instead. This controller is kept for API compatibility but all functionality has been migrated.")]
    public class ManagerController : ControllerBase
    {
        private readonly IRagOrchestrator _ragOrchestrator;
        private readonly ILogger<ManagerController> _logger;

        public ManagerController(
            IRagOrchestrator ragOrchestrator,
            ILogger<ManagerController> logger)
        {
            _ragOrchestrator = ragOrchestrator;
            _logger = logger;
        }

        /// <summary>
        /// [DEPRECATED] تسجيل قاعدة بيانات - Moved to RAG Engine
        /// The RAG Engine dynamically loads schema from the database on each request.
        /// </summary>
        [HttpPost("register-database")]
        [Obsolete("Database registration is no longer required. The RAG Engine reads schema dynamically.")]
        public IActionResult RegisterDatabase([FromBody] RegisterDatabaseRequest request)
        {
            _logger.LogInformation("[DEPRECATED] RegisterDatabase called - RAG Engine loads schema dynamically");
            
            return Ok(new RegisterDatabaseResponse
            {
                Success = true,
                DatabaseName = request.DatabaseName,
                RegisteredTables = request.Tables?.Count ?? 0,
                Message = "[DEPRECATED] Database registration is no longer required. The RAG Engine reads schema dynamically from the database on each query. Use /api/smartquery/rag-query instead."
            });
        }

        /// <summary>
        /// [DEPRECATED] معالجة كلام المستخدم - Use SmartQueryController.RagQuery instead
        /// Redirects to RAG Engine processing
        /// </summary>
        [HttpPost("process")]
        [Obsolete("Use /api/smartquery/rag-query instead. This endpoint is deprecated.")]
        public async Task<IActionResult> ProcessSpeech([FromBody] ProcessSpeechRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Speech))
            {
                return BadRequest(new ErrorResponse
                {
                    Error = "SPEECH_REQUIRED",
                    Message = "Speech input is required"
                });
            }

            _logger.LogInformation("[DEPRECATED] ProcessSpeech called - Redirecting to RAG Engine");

            // Redirect to RAG processing
            var ragRequest = new RagRequest
            {
                Speech = request.Speech,
                DatabaseId = request.SessionId ?? Guid.NewGuid(),
                DbType = "SQLServer" // Default, should be inferred from context
            };

            try
            {
                var ragResult = await _ragOrchestrator.ProcessAsync(ragRequest);

                var response = new ProcessSpeechResponse
                {
                    Success = ragResult.Success,
                    SessionId = ragRequest.DatabaseId,
                    GeneratedSql = ragResult.GeneratedSql,
                    DataPreview = new Dictionary<string, object>(),
                    Warnings = ragResult.Validation?.Errors?.Select(e => e.Message).ToList() ?? new List<string>(),
                    ManagerContributions = new List<ManagerContributionDto>(), // Legacy format empty
                    RequiresConfirmation = !ragResult.Validation?.IsValid ?? true
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "RAG processing failed");
                return StatusCode(500, new ErrorResponse
                {
                    Error = "RAG_PROCESSING_FAILED",
                    Message = ex.Message
                });
            }
        }

        /// <summary>
        /// [DEPRECATED] اجتماع المديرين - Replaced by RAG Engine unified processing
        /// </summary>
        [HttpPost("meeting")]
        [Obsolete("Manager meetings are no longer needed. The RAG Engine handles complex multi-table queries automatically.")]
        public async Task<IActionResult> ConductMeeting([FromBody] ConductMeetingRequest request)
        {
            _logger.LogInformation("[DEPRECATED] ConductMeeting called");

            // The RAG Engine handles multi-table analysis automatically
            var ragRequest = new RagRequest
            {
                Speech = request.Topic,
                DatabaseId = Guid.NewGuid(),
                DbType = "SQLServer"
            };

            var ragResult = await _ragOrchestrator.ProcessAsync(ragRequest);

            return Ok(new ConductMeetingResponse
            {
                Success = ragResult.Success,
                Topic = request.Topic,
                Participants = ragResult.RelevantTables ?? new List<string>(),
                Decisions = new List<string> { ragResult.Explanation },
                FinalDecision = ragResult.GeneratedSql
            });
        }

        /// <summary>
        /// [DEPRECATED] التحقق من عملية معقدة - Replaced by RAG Engine validation
        /// </summary>
        [HttpPost("validate")]
        [Obsolete("Use RAG Engine validation via /api/smartquery/rag-query")]
        public async Task<IActionResult> ValidateCrossTable([FromBody] ValidateRequest request)
        {
            _logger.LogInformation("[DEPRECATED] ValidateCrossTable called");

            var ragRequest = new RagRequest
            {
                Speech = $"Validate {request.Operation} on tables: {string.Join(", ", request.TargetTables)}",
                DatabaseId = Guid.NewGuid(),
                DbType = "SQLServer"
            };

            var ragResult = await _ragOrchestrator.ProcessAsync(ragRequest);

            return Ok(new ValidateResponse
            {
                CanProceed = ragResult.Validation?.IsValid ?? false,
                Operation = request.Operation,
                Validations = (ragResult.RelevantTables ?? new List<string>()).Select(t => new TableValidationDto
                {
                    TableName = t,
                    CanProceed = true,
                    Warnings = ragResult.Validation?.Errors?.Select(e => e.Message).ToList() ?? new List<string>()
                }).ToList(),
                Errors = ragResult.Validation?.Errors?.Select(e => e.Message).ToList() ?? new List<string>(),
                AllWarnings = ragResult.Validation?.Warnings ?? new List<string>()
            });
        }

        /// <summary>
        /// [DEPRECATED] بناء استعلام معقد - Use RAG Engine instead
        /// </summary>
        [HttpPost("build-query")]
        [Obsolete("Use /api/smartquery/rag-query for complex query generation")]
        public async Task<IActionResult> BuildComplexQuery([FromBody] BuildQueryRequest request)
        {
            _logger.LogInformation("[DEPRECATED] BuildComplexQuery called - Using RAG Engine");

            var ragRequest = new RagRequest
            {
                Speech = request.Speech,
                DatabaseId = Guid.NewGuid(),
                DbType = "SQLServer"
            };

            var ragResult = await _ragOrchestrator.ProcessAsync(ragRequest);

            return Ok(new BuildQueryResponse
            {
                Success = ragResult.Success,
                GeneratedSql = ragResult.GeneratedSql,
                InvolvedTables = ragResult.RelevantTables ?? request.InvolvedTables
            });
        }

        /// <summary>
        /// [DEPRECATED] قائمة قواعد البيانات - RAG Engine doesn't require registration
        /// </summary>
        [HttpGet("databases")]
        [Obsolete("RAG Engine processes databases on-demand without registration")]
        public IActionResult GetRegisteredDatabases()
        {
            return Ok(new DatabasesListResponse
            {
                Databases = new List<string>(),
                Count = 0,
                Message = "[DEPRECATED] RAG Engine processes databases on-demand without registration. Use /api/smartquery/rag-query."
            });
        }
    }

    // ==================== DTOs ====================

    public class RegisterDatabaseRequest
    {
        public Guid DatabaseId { get; set; } = Guid.NewGuid();
        public string DatabaseName { get; set; }
        public string Description { get; set; }
        public List<TableSchemaInfo> Tables { get; set; } = new();
        public List<TableRelationshipInfo> Relationships { get; set; } = new();
    }

    public class RegisterDatabaseResponse
    {
        public bool Success { get; set; }
        public string DatabaseName { get; set; }
        public int RegisteredTables { get; set; }
        public string Message { get; set; }
    }

    public class ProcessSpeechRequest
    {
        public string Speech { get; set; }
        public string DatabaseName { get; set; }
        public Guid? SessionId { get; set; }
    }

    public class ProcessSpeechResponse
    {
        public bool Success { get; set; }
        public Guid SessionId { get; set; }
        public string GeneratedSql { get; set; }
        public Dictionary<string, object> DataPreview { get; set; }
        public List<string> Warnings { get; set; }
        public List<ManagerContributionDto> ManagerContributions { get; set; }
        public bool RequiresConfirmation { get; set; }
    }

    public class ManagerContributionDto
    {
        public string ManagerId { get; set; }
        public string TableName { get; set; }
        public string Contribution { get; set; }
        public int ExecutionTimeMs { get; set; }
    }

    public class ConductMeetingRequest
    {
        public string Topic { get; set; }
        public string DatabaseName { get; set; }
        public List<string> InvolvedTables { get; set; }
    }

    public class ConductMeetingResponse
    {
        public bool Success { get; set; }
        public string Topic { get; set; }
        public List<string> Participants { get; set; }
        public List<string> Decisions { get; set; }
        public string FinalDecision { get; set; }
    }

    public class ValidateRequest
    {
        public string Operation { get; set; }
        public string DatabaseName { get; set; }
        public List<string> TargetTables { get; set; }
    }

    public class ValidateResponse
    {
        public bool CanProceed { get; set; }
        public string Operation { get; set; }
        public List<TableValidationDto> Validations { get; set; }
        public List<string> Errors { get; set; }
        public List<string> AllWarnings { get; set; }
    }

    public class TableValidationDto
    {
        public string TableName { get; set; }
        public bool CanProceed { get; set; }
        public List<string> Warnings { get; set; }
    }

    public class BuildQueryRequest
    {
        public string Speech { get; set; }
        public string DatabaseName { get; set; }
        public List<string> InvolvedTables { get; set; }
    }

    public class BuildQueryResponse
    {
        public bool Success { get; set; }
        public string GeneratedSql { get; set; }
        public List<string> InvolvedTables { get; set; }
    }

    public class DatabasesListResponse
    {
        public List<string> Databases { get; set; }
        public int Count { get; set; }
        public string Message { get; set; }
    }

    public class ManagerErrorResponse
    {
        public string Error { get; set; }
        public string Message { get; set; }
    }

}
