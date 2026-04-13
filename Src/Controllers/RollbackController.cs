using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.Rag;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;
using Wisc.Mind.Services;

namespace Wisc.Mind.API.Controllers
{
    /// <summary>
    /// Phase 4-4: Rollback Dashboard Controller
    /// API for viewing failed transactions and manual rollback operations
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin,Operator")]
    public class RollbackController : ControllerBase
    {
        private readonly ITransactionOrchestrator _transactionOrchestrator;
        private readonly IAuditService _auditService;
        private readonly ILogger<RollbackController> _logger;

        public RollbackController(
            ITransactionOrchestrator transactionOrchestrator,
            IAuditService auditService,
            ILogger<RollbackController> logger)
        {
            _transactionOrchestrator = transactionOrchestrator;
            _auditService = auditService;
            _logger = logger;
        }

        /// <summary>
        /// Get list of failed transactions with compensation status
        /// </summary>
        [HttpGet("failed")]
        public async Task<ActionResult<FailedTransactionsResponse>> GetFailedTransactions(
            [FromQuery] DateTime? fromDate = null,
            [FromQuery] DateTime? toDate = null,
            [FromQuery] int pageSize = 50,
            [FromQuery] int pageNumber = 1,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var from = fromDate ?? DateTime.UtcNow.AddDays(-7);
                var to = toDate ?? DateTime.UtcNow;

                // Get failed audit logs (DML operations with failure)
                var auditLogs = await _auditService.SearchAuditLogsAsync(
                    null, null, from, to, false, pageSize * 2, pageNumber);

                // Filter to DML operations only
                var dmlOperations = auditLogs
                    .Where(a => !string.IsNullOrEmpty(a.OperationType) &&
                                (a.OperationType == "INSERT" || a.OperationType == "UPDATE" || a.OperationType == "DELETE"))
                    .ToList();

                var transactions = dmlOperations.Select(a => new FailedTransactionDto
                {
                    TransactionId = a.TransactionId,
                    AuditId = a.Id,
                    OperationType = a.OperationType ?? "UNKNOWN",
                    TableName = a.TableName ?? "UNKNOWN",
                    UserRequest = a.UserRequest,
                    FailedAt = a.ExecutedAt,
                    ErrorMessage = a.ErrorMessage ?? "Unknown error",
                    UserId = a.UserId ?? Guid.Empty,
                    UserName = a.UserName ?? "Unknown",
                    AffectedRows = a.AffectedRows ?? 0,
                    HasRollbackData = !string.IsNullOrEmpty(a.JsonPayload),
                    CanRollback = !string.IsNullOrEmpty(a.JsonPayload) && a.OperationType == "UPDATE",
                    CompensationStatus = GetCompensationStatus(a)
                }).ToList();

                _logger.LogInformation(
                    "Retrieved {Count} failed transactions from {From} to {To}",
                    transactions.Count, from, to);

                return Ok(new FailedTransactionsResponse
                {
                    Transactions = transactions,
                    TotalCount = transactions.Count,
                    PageSize = pageSize,
                    PageNumber = pageNumber,
                    FromDate = from,
                    ToDate = to
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve failed transactions");
                return StatusCode(500, new { Error = "Failed to retrieve transaction history" });
            }
        }

        /// <summary>
        /// Get transaction status and details
        /// </summary>
        [HttpGet("status/{transactionId}")]
        public async Task<ActionResult<TransactionStatusDto>> GetTransactionStatus(
            string transactionId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!Guid.TryParse(transactionId, out var txGuid))
                {
                    return BadRequest(new { Error = "Invalid transaction ID format" });
                }

                var status = await _transactionOrchestrator.GetTransactionStatusAsync(txGuid);

                var dto = new TransactionStatusDto
                {
                    TransactionId = status.TransactionId,
                    State = status.State.ToString(),
                    StartedAt = status.StartedAt,
                    Duration = status.Duration,
                    CompletedOperations = status.CompletedOperations,
                    FailedOperations = status.FailedOperations,
                    CurrentOperation = status.CurrentOperation,
                    Operations = status.Operations.Select(o => new OperationStepDto
                    {
                        StepId = o.StepId,
                        StepNumber = o.StepNumber,
                        Description = o.Description,
                        Sql = o.Sql?.Length > 200 ? o.Sql.Substring(0, 200) + "..." : o.Sql,
                        State = o.State.ToString(),
                        ExecutedAt = o.ExecutedAt,
                        AffectedRows = o.AffectedRows,
                        ErrorMessage = o.ErrorMessage,
                        HasCompensation = !string.IsNullOrEmpty(o.CompensationSql)
                    }).ToList()
                };

                return Ok(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get transaction status for {TransactionId}", transactionId);
                return NotFound(new { Error = $"Transaction {transactionId} not found" });
            }
        }

        /// <summary>
        /// Manually trigger rollback for a transaction
        /// </summary>
        [HttpPost("rollback/{transactionId}")]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<RollbackResultDto>> TriggerRollback(
            string transactionId,
            [FromBody] RollbackRequest request,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!Guid.TryParse(transactionId, out var txGuid))
                {
                    return BadRequest(new { Error = "Invalid transaction ID format" });
                }

                _logger.LogWarning(
                    "🚨 MANUAL ROLLBACK triggered | Transaction: {TransactionId} | Reason: {Reason} | User: {User}",
                    transactionId, request.Reason, User.Identity?.Name ?? "Unknown");

                var result = await _transactionOrchestrator.RollbackAsync(
                    txGuid,
                    $"Manual rollback by {User.Identity?.Name}: {request.Reason}",
                    cancellationToken);

                var dto = new RollbackResultDto
                {
                    Success = result.Success,
                    TransactionId = result.TransactionId.ToString(),
                    RolledBackAt = result.RolledBackAt,
                    Reason = result.Reason,
                    CompensationExecuted = result.CompensationExecuted,
                    Compensations = result.Compensations.Select(c => new CompensationResultDto
                    {
                        StepId = c.StepId,
                        Success = c.Success,
                        CompensationSql = c.CompensationSql,
                        ErrorMessage = c.ErrorMessage
                    }).ToList(),
                    ErrorMessage = result.ErrorMessage
                };

                if (result.Success)
                {
                    _logger.LogInformation(
                        "✅ Manual rollback completed for {TransactionId}",
                        transactionId);
                    return Ok(dto);
                }
                else
                {
                    _logger.LogError(
                        "❌ Manual rollback failed for {TransactionId}: {Error}",
                        transactionId, result.ErrorMessage);
                    return StatusCode(500, dto);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Manual rollback failed for {TransactionId}", transactionId);
                return StatusCode(500, new RollbackResultDto
                {
                    Success = false,
                    TransactionId = transactionId,
                    ErrorMessage = ex.Message
                });
            }
        }

        /// <summary>
        /// Get compensation status for a specific step
        /// </summary>
        [HttpGet("compensation/{stepId}")]
        public async Task<ActionResult<CompensationStatusDto>> GetCompensationStatus(
            string stepId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!Guid.TryParse(stepId, out var stepGuid))
                {
                    return BadRequest(new { Error = "Invalid step ID format" });
                }

                // Find the transaction containing this step
                // This is a simplified version - in production, you'd query by step ID directly
                var status = new CompensationStatusDto
                {
                    StepId = stepGuid,
                    CompensationAvailable = false,
                    Status = "Unknown"
                };

                return Ok(status);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get compensation status for {StepId}", stepId);
                return StatusCode(500, new { Error = "Failed to retrieve compensation status" });
            }
        }

        /// <summary>
        /// Get rollback statistics
        /// </summary>
        [HttpGet("statistics")]
        public async Task<ActionResult<RollbackStatisticsDto>> GetStatistics(
            [FromQuery] DateTime? fromDate = null,
            [FromQuery] DateTime? toDate = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var from = fromDate ?? DateTime.UtcNow.AddDays(-30);
                var to = toDate ?? DateTime.UtcNow;

                // Get statistics from audit service
                var auditStats = await _auditService.GetStatisticsAsync(from, to);

                // Get failed operations in date range
                var failedLogs = await _auditService.SearchAuditLogsAsync(
                    null, null, from, to, false, 1000, 1);

                var dmlFailures = failedLogs
                    .Where(a => !string.IsNullOrEmpty(a.OperationType) &&
                                (a.OperationType == "INSERT" || a.OperationType == "UPDATE" || a.OperationType == "DELETE"))
                    .ToList();

                var stats = new RollbackStatisticsDto
                {
                    FromDate = from,
                    ToDate = to,
                    TotalOperations = auditStats.TotalQueries,
                    FailedOperations = dmlFailures.Count,
                    SuccessRate = auditStats.SuccessRate,
                    AverageProcessingTimeMs = auditStats.AverageProcessingTimeMs,
                    RollbackCount = dmlFailures.Count(f => !string.IsNullOrEmpty(f.TransactionId)),
                    CompensationSuccessCount = 0, // Would need to track this separately
                    CompensationFailureCount = 0,
                    OperationsByType = dmlFailures
                        .GroupBy(f => f.OperationType ?? "UNKNOWN")
                        .ToDictionary(g => g.Key, g => g.Count()),
                    RecentFailures = dmlFailures
                        .OrderByDescending(f => f.ExecutedAt)
                        .Take(10)
                        .Select(f => new RecentFailureDto
                        {
                            TransactionId = f.TransactionId,
                            OperationType = f.OperationType ?? "UNKNOWN",
                            TableName = f.TableName ?? "UNKNOWN",
                            FailedAt = f.ExecutedAt,
                            ErrorMessage = f.ErrorMessage?.Length > 100
                                ? f.ErrorMessage.Substring(0, 100) + "..."
                                : f.ErrorMessage ?? "Unknown error"
                        }).ToList()
                };

                return Ok(stats);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get rollback statistics");
                return StatusCode(500, new { Error = "Failed to retrieve statistics" });
            }
        }

        /// <summary>
        /// Preview what a rollback would do (dry-run rollback)
        /// </summary>
        [HttpPost("preview-rollback/{transactionId}")]
        public async Task<ActionResult<RollbackPreviewDto>> PreviewRollback(
            string transactionId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!Guid.TryParse(transactionId, out var txGuid))
                {
                    return BadRequest(new { Error = "Invalid transaction ID format" });
                }

                // Get transaction status
                var status = await _transactionOrchestrator.GetTransactionStatusAsync(txGuid);

                // Build preview of what would be rolled back
                var preview = new RollbackPreviewDto
                {
                    TransactionId = txGuid,
                    State = status.State.ToString(),
                    CanRollback = status.State == TransactionState.Active ||
                                  status.State == TransactionState.Failed ||
                                  status.State == TransactionState.Committed,
                    StepsToCompensate = status.Operations
                        .Where(o => o.State == OperationState.Success)
                        .Select(o => new CompensationStepPreviewDto
                        {
                            StepId = o.StepId,
                            StepNumber = o.StepNumber,
                            Description = o.Description,
                            AffectedRows = o.AffectedRows,
                            HasCompensationSql = !string.IsNullOrEmpty(o.CompensationSql),
                            CompensationSql = o.CompensationSql?.Length > 200
                                ? o.CompensationSql.Substring(0, 200) + "..."
                                : o.CompensationSql,
                            Impact = AssessCompensationImpact(o)
                        }).ToList(),
                    EstimatedImpact = $"Would compensate {status.Operations.Count(o => o.State == OperationState.Success)} successful operations",
                    Warnings = GenerateRollbackWarnings(status)
                };

                return Ok(preview);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to preview rollback for {TransactionId}", transactionId);
                return StatusCode(500, new { Error = "Failed to generate rollback preview" });
            }
        }

        #region Private Helpers

        private string GetCompensationStatus(QueryAuditLog auditLog)
        {
            if (string.IsNullOrEmpty(auditLog.JsonPayload))
                return "NoCompensationData";

            if (auditLog.Success)
                return "NotNeeded";

            return auditLog.OperationType == "UPDATE" ? "Available" : "Limited";
        }

        private string AssessCompensationImpact(OperationStep step)
        {
            if (string.IsNullOrEmpty(step.CompensationSql))
                return "No compensation SQL defined";

            if (step.AffectedRows == 0)
                return "No rows affected - no compensation needed";

            if (step.AffectedRows > 100)
                return $"High impact - {step.AffectedRows} rows";

            return $"Standard - {step.AffectedRows} rows";
        }

        private List<string> GenerateRollbackWarnings(TransactionStatus status)
        {
            var warnings = new List<string>();

            if (status.State == TransactionState.Committed)
            {
                warnings.Add("⚠️ Transaction already committed - rollback will use compensating transactions which may not fully restore original state");
            }

            if (status.State == TransactionState.RolledBack)
            {
                warnings.Add("⚠️ Transaction already rolled back - no action needed");
            }

            var noCompensation = status.Operations.Count(o => o.State == OperationState.Success && string.IsNullOrEmpty(o.CompensationSql));
            if (noCompensation > 0)
            {
                warnings.Add($"⚠️ {noCompensation} step(s) lack compensation SQL - partial rollback only");
            }

            return warnings;
        }

        #endregion
    }

    #region DTOs

    public class FailedTransactionsResponse
    {
        public List<FailedTransactionDto> Transactions { get; set; } = new();
        public int TotalCount { get; set; }
        public int PageSize { get; set; }
        public int PageNumber { get; set; }
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
    }

    public class FailedTransactionDto
    {
        public string? TransactionId { get; set; }
        public Guid AuditId { get; set; }
        public string OperationType { get; set; } = string.Empty;
        public string TableName { get; set; } = string.Empty;
        public string UserRequest { get; set; } = string.Empty;
        public DateTime FailedAt { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
        public Guid UserId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public int AffectedRows { get; set; }
        public bool HasRollbackData { get; set; }
        public bool CanRollback { get; set; }
        public string CompensationStatus { get; set; } = string.Empty;
    }

    public class TransactionStatusDto
    {
        public Guid TransactionId { get; set; }
        public string State { get; set; } = string.Empty;
        public DateTime StartedAt { get; set; }
        public TimeSpan Duration { get; set; }
        public int CompletedOperations { get; set; }
        public int FailedOperations { get; set; }
        public string? CurrentOperation { get; set; }
        public List<OperationStepDto> Operations { get; set; } = new();
    }

    public class OperationStepDto
    {
        public Guid StepId { get; set; }
        public int StepNumber { get; set; }
        public string? Description { get; set; }
        public string? Sql { get; set; }
        public string State { get; set; } = string.Empty;
        public DateTime ExecutedAt { get; set; }
        public int AffectedRows { get; set; }
        public string? ErrorMessage { get; set; }
        public bool HasCompensation { get; set; }
    }

    public class RollbackRequest
    {
        public string Reason { get; set; } = string.Empty;
        public bool Force { get; set; } = false;
    }

    public class RollbackResultDto
    {
        public bool Success { get; set; }
        public string TransactionId { get; set; } = string.Empty;
        public DateTime RolledBackAt { get; set; }
        public string Reason { get; set; } = string.Empty;
        public bool CompensationExecuted { get; set; }
        public List<CompensationResultDto> Compensations { get; set; } = new();
        public string? ErrorMessage { get; set; }
    }

    public class CompensationResultDto
    {
        public Guid StepId { get; set; }
        public bool Success { get; set; }
        public string? CompensationSql { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public class CompensationStatusDto
    {
        public Guid StepId { get; set; }
        public string Status { get; set; } = string.Empty;
        public bool CompensationAvailable { get; set; }
        public string? CompensationSql { get; set; }
        public string? LastError { get; set; }
    }

    public class RollbackStatisticsDto
    {
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public int TotalOperations { get; set; }
        public int FailedOperations { get; set; }
        public double SuccessRate { get; set; }
        public long AverageProcessingTimeMs { get; set; }
        public int RollbackCount { get; set; }
        public int CompensationSuccessCount { get; set; }
        public int CompensationFailureCount { get; set; }
        public Dictionary<string, int> OperationsByType { get; set; } = new();
        public List<RecentFailureDto> RecentFailures { get; set; } = new();
    }

    public class RecentFailureDto
    {
        public string? TransactionId { get; set; }
        public string OperationType { get; set; } = string.Empty;
        public string TableName { get; set; } = string.Empty;
        public DateTime FailedAt { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
    }

    public class RollbackPreviewDto
    {
        public Guid TransactionId { get; set; }
        public string State { get; set; } = string.Empty;
        public bool CanRollback { get; set; }
        public List<CompensationStepPreviewDto> StepsToCompensate { get; set; } = new();
        public string EstimatedImpact { get; set; } = string.Empty;
        public List<string> Warnings { get; set; } = new();
    }

    public class CompensationStepPreviewDto
    {
        public Guid StepId { get; set; }
        public int StepNumber { get; set; }
        public string? Description { get; set; }
        public int AffectedRows { get; set; }
        public bool HasCompensationSql { get; set; }
        public string? CompensationSql { get; set; }
        public string Impact { get; set; } = string.Empty;
    }

    #endregion
}
