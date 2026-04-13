using Microsoft.EntityFrameworkCore;
using Wisc.Mind.Infrastructure.Data;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// تنفيذ خدمة تسجيل تدقيق الاستعلامات
    /// Task 9: Audit Trail - تسجيل كل Query مُولد للمراجعة
    /// </summary>
    public class AuditService : IAuditService
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly IUserContext _userContext;
        private readonly ILogger<AuditService> _logger;

        public AuditService(
            WiscMindDbContext dbContext,
            IUserContext userContext,
            ILogger<AuditService> logger)
        {
            _dbContext = dbContext;
            _userContext = userContext;
            _logger = logger;
        }

        /// <summary>
        /// تسجيل استعلام جديد في قاعدة البيانات
        /// </summary>
        public async Task<Guid> LogQueryAsync(
            Guid? databaseId,
            string userRequest,
            string? generatedSql,
            string? detectedIntent,
            bool success,
            string? errorMessage = null,
            long processingTimeMs = 0,
            int tokenCount = 0,
            bool wasRetried = false,
            int retryCount = 0)
        {
            try
            {
                var auditLog = new QueryAuditLog
                {
                    DatabaseId = databaseId,
                    UserId = _userContext.CurrentUserId,
                    UserName = _userContext.CurrentUserName,
                    ClientIp = _userContext.ClientIp,
                    UserRequest = userRequest.Length > 1000 ? userRequest.Substring(0, 1000) : userRequest,
                    GeneratedSql = generatedSql?.Length > 4000 ? generatedSql.Substring(0, 4000) : generatedSql,
                    DetectedIntent = detectedIntent,
                    Success = success,
                    ErrorMessage = errorMessage?.Length > 2000 ? errorMessage.Substring(0, 2000) : errorMessage,
                    ProcessingTimeMs = processingTimeMs,
                    TokenCount = tokenCount,
                    WasRetried = wasRetried,
                    RetryCount = retryCount,
                    ExecutedAt = DateTime.UtcNow
                };

                await _dbContext.Set<QueryAuditLog>().AddAsync(auditLog);
                await _dbContext.SaveChangesAsync();

                _logger.LogInformation(
                    "📝 Audit log created | Id: {AuditId} | User: {UserId} | DB: {DatabaseId} | Success: {Success} | Time: {Time}ms",
                    auditLog.Id,
                    auditLog.UserId,
                    databaseId,
                    success,
                    processingTimeMs);

                return auditLog.Id;
            }
            catch (Exception ex)
            {
                // Don't throw - audit failure shouldn't break the main flow
                _logger.LogError(ex, "❌ Failed to create audit log (non-critical)");
                return Guid.Empty;
            }
        }

        /// <summary>
        /// الحصول على سجل تدقيق حسب المعرف
        /// </summary>
        public async Task<QueryAuditLog?> GetAuditLogAsync(Guid auditId)
        {
            return await _dbContext.Set<QueryAuditLog>()
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == auditId);
        }

        /// <summary>
        /// البحث في سجلات التدقيق مع التصفية
        /// </summary>
        public async Task<List<QueryAuditLog>> SearchAuditLogsAsync(
            Guid? databaseId = null,
            Guid? userId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            bool? success = null,
            int pageSize = 50,
            int pageNumber = 1)
        {
            var query = _dbContext.Set<QueryAuditLog>().AsNoTracking().AsQueryable();

            if (databaseId.HasValue)
                query = query.Where(a => a.DatabaseId == databaseId);

            if (userId.HasValue)
                query = query.Where(a => a.UserId == userId);

            if (fromDate.HasValue)
                query = query.Where(a => a.ExecutedAt >= fromDate);

            if (toDate.HasValue)
                query = query.Where(a => a.ExecutedAt <= toDate);

            if (success.HasValue)
                query = query.Where(a => a.Success == success);

            return await query
                .OrderByDescending(a => a.ExecutedAt)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
        }

        /// <summary>
        /// الحصول على إحصائيات الاستخدام
        /// </summary>
        public async Task<AuditStatistics> GetStatisticsAsync(DateTime? fromDate = null, DateTime? toDate = null)
        {
            var query = _dbContext.Set<QueryAuditLog>().AsNoTracking().AsQueryable();

            if (fromDate.HasValue)
                query = query.Where(a => a.ExecutedAt >= fromDate);

            if (toDate.HasValue)
                query = query.Where(a => a.ExecutedAt <= toDate);

            var totalQueries = await query.CountAsync();
            var successfulQueries = await query.Where(a => a.Success).CountAsync();
            var failedQueries = totalQueries - successfulQueries;
            var avgTime = await query.AverageAsync(a => (long?)a.ProcessingTimeMs) ?? 0;
            var totalTokens = await query.SumAsync(a => (long?)a.TokenCount) ?? 0;
            var uniqueUsers = await query.Select(a => a.UserId).Distinct().CountAsync();
            var uniqueDatabases = await query.Select(a => a.DatabaseId).Distinct().CountAsync();

            return new AuditStatistics
            {
                TotalQueries = totalQueries,
                SuccessfulQueries = successfulQueries,
                FailedQueries = failedQueries,
                SuccessRate = totalQueries > 0 ? (double)successfulQueries / totalQueries * 100 : 0,
                AverageProcessingTimeMs = (long)avgTime,
                TotalTokensUsed = totalTokens,
                UniqueUsers = uniqueUsers,
                UniqueDatabases = uniqueDatabases
            };
        }

        /// <summary>
        /// تسجيل استعلام من RagResult (Helper method)
        /// </summary>
        public async Task<Guid> LogRagResultAsync(
            Guid? databaseId,
            string userRequest,
            RagResult result,
            long processingTimeMs)
        {
            return await LogQueryAsync(
                databaseId: databaseId,
                userRequest: userRequest,
                generatedSql: result.GeneratedSql,
                detectedIntent: result.DetectedIntent,
                success: result.Success,
                errorMessage: result.ErrorMessage,
                processingTimeMs: processingTimeMs,
                tokenCount: result.TokenCount,
                wasRetried: result.WasRetried,
                retryCount: result.RetryCount);
        }

        /// <summary>
        /// Phase 3-2: Log DML action with row-level audit payload (Undo Foundation)
        /// </summary>
        public async Task<Guid> LogActionAsync(
            Guid? databaseId,
            string userRequest,
            string? generatedSql,
            string? detectedIntent,
            string operationType,
            string tableName,
            int affectedRows,
            RowLevelAuditPayload? jsonPayload,
            bool success,
            string? transactionId = null,
            string? errorMessage = null,
            long processingTimeMs = 0)
        {
            try
            {
                // Serialize payload to JSON if provided
                string? jsonPayloadString = null;
                if (jsonPayload != null)
                {
                    jsonPayloadString = System.Text.Json.JsonSerializer.Serialize(jsonPayload, new System.Text.Json.JsonSerializerOptions
                    {
                        WriteIndented = false,
                        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
                    });

                    // Truncate if too large (max 8000 chars for safety)
                    if (jsonPayloadString.Length > 8000)
                    {
                        jsonPayloadString = jsonPayloadString.Substring(0, 8000) + "...[TRUNCATED]";
                    }
                }

                var auditLog = new QueryAuditLog
                {
                    DatabaseId = databaseId,
                    UserId = _userContext.CurrentUserId,
                    UserName = _userContext.CurrentUserName,
                    ClientIp = _userContext.ClientIp,
                    UserRequest = userRequest.Length > 1000 ? userRequest.Substring(0, 1000) : userRequest,
                    GeneratedSql = generatedSql?.Length > 4000 ? generatedSql.Substring(0, 4000) : generatedSql,
                    DetectedIntent = detectedIntent,
                    // Phase 3-2: Row-level audit fields
                    OperationType = operationType,
                    TableName = tableName,
                    AffectedRows = affectedRows,
                    JsonPayload = jsonPayloadString,
                    TransactionId = transactionId,
                    Success = success,
                    ErrorMessage = errorMessage?.Length > 2000 ? errorMessage.Substring(0, 2000) : errorMessage,
                    ProcessingTimeMs = processingTimeMs,
                    ExecutedAt = DateTime.UtcNow
                };

                await _dbContext.Set<QueryAuditLog>().AddAsync(auditLog);
                await _dbContext.SaveChangesAsync();

                _logger.LogInformation(
                    "📝 Action logged | Id: {AuditId} | User: {UserId} | Operation: {Operation} | Table: {Table} | Rows: {Rows} | Success: {Success}",
                    auditLog.Id,
                    auditLog.UserId,
                    operationType,
                    tableName,
                    affectedRows,
                    success);

                return auditLog.Id;
            }
            catch (Exception ex)
            {
                // Don't throw - audit failure shouldn't break the main flow
                _logger.LogError(ex, "❌ Failed to log action (non-critical)");
                return Guid.Empty;
            }
        }

        /// <summary>
        /// Phase 3-2: Get audit logs with row-level data for undo operations
        /// </summary>
        public async Task<List<QueryAuditLog>> GetActionLogsForUndoAsync(
            string tableName,
            DateTime fromDate,
            string? operationType = null)
        {
            var query = _dbContext.Set<QueryAuditLog>()
                .AsNoTracking()
                .Where(a => a.TableName == tableName && a.ExecutedAt >= fromDate)
                .Where(a => a.JsonPayload != null); // Only rows with payload

            if (!string.IsNullOrEmpty(operationType))
                query = query.Where(a => a.OperationType == operationType);

            return await query
                .OrderByDescending(a => a.ExecutedAt)
                .Take(100) // Limit for performance
                .ToListAsync();
        }
    }
}
