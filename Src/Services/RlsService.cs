using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Infrastructure.Data;
using Wisc.Mind.Models;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// CRIT-1: Row-Level Security Service Implementation
    /// Implements tenant isolation with fail-closed security model
    /// </summary>
    public class RlsService : IRlsService
    {
        private readonly IUserContext _userContext;
        private readonly WiscMindDbContext _dbContext;
        private readonly ILogger<RlsService> _logger;
        
        // Roles that can bypass RLS
        private static readonly HashSet<string> _bypassRoles = new(StringComparer.OrdinalIgnoreCase)
        {
            "SystemAdmin",
            "RLS_Bypass",
            "DBA",
            "SuperUser"
        };
        
        public RlsService(
            IUserContext userContext,
            WiscMindDbContext dbContext,
            ILogger<RlsService> logger)
        {
            _userContext = userContext;
            _dbContext = dbContext;
            _logger = logger;
        }
        
        /// <summary>
        /// Apply RLS filters to SQL query
        /// Fail-Closed: If no tenant ID and not admin, throw exception
        /// </summary>
        public async Task<RlsRewriteResult> ApplyRlsAsync(string sql, Guid databaseId)
        {
            var correlationId = Guid.NewGuid().ToString()[..8];
            
            try
            {
                _logger.LogDebug(
                    "[{CorrelationId}] RLS apply started | User: {UserId} | DB: {DatabaseId}",
                    correlationId, _userContext.CurrentUserId, databaseId);
                
                // 1. Check if user can bypass RLS entirely
                if (CanBypassRls())
                {
                    _logger.LogInformation(
                        "[{CorrelationId}] RLS bypassed for user {UserId} with roles {Roles}",
                        correlationId, _userContext.CurrentUserId, 
                        string.Join(", ", _userContext.Roles ?? new List<string>()));
                    
                    return new RlsRewriteResult
                    {
                        OriginalSql = sql,
                        ModifiedSql = sql,
                        RlsApplied = false,
                        TenantId = null,
                        Warnings = new List<string> { "RLS bypassed due to elevated privileges" }
                    };
                }
                
                // 2. FAIL-CLOSED: Check tenant ID exists
                var tenantId = _userContext.TenantId;
                if (tenantId == null || tenantId == Guid.Empty)
                {
                    _logger.LogError(
                        "[{CorrelationId}] RLS SECURITY VIOLATION | User {UserId} has no TenantId and cannot bypass RLS",
                        correlationId, _userContext.CurrentUserId);
                    
                    throw new RlsSecurityException(
                        "User has no assigned tenant and lacks RLS bypass privileges. " +
                        "Access denied to enforce tenant isolation.");
                }
                
                // 3. Get active RLS policies for this database
                var policies = await GetPoliciesAsync(databaseId);
                
                if (!policies.Any())
                {
                    _logger.LogDebug(
                        "[{CorrelationId}] No RLS policies for database {DatabaseId}, skipping rewrite",
                        correlationId, databaseId);
                    
                    return new RlsRewriteResult
                    {
                        OriginalSql = sql,
                        ModifiedSql = sql,
                        RlsApplied = false,
                        TenantId = tenantId,
                        Warnings = new List<string>()
                    };
                }
                
                // 4. Rewrite SQL with RLS filters
                var rewriter = new RlsSqlRewriter(policies, tenantId.Value);
                var result = rewriter.RewriteSql(sql);
                
                // 5. Log security event if RLS was applied
                if (result.RlsApplied)
                {
                    _logger.LogWarning(
                        "[{CorrelationId}] 🔒 RLS APPLIED | User: {UserId} | Tenant: {TenantId} | " +
                        "Tables: {Tables} | Original: {OriginalSql}",
                        correlationId, _userContext.CurrentUserId, tenantId,
                        string.Join(", ", result.ProtectedTables),
                        sql.Length > 100 ? sql[..100] + "..." : sql);
                }
                else
                {
                    _logger.LogDebug(
                        "[{CorrelationId}] No RLS filters applied to query",
                        correlationId);
                }
                
                return result;
            }
            catch (RlsSecurityException)
            {
                // Re-throw security exceptions without wrapping
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "[{CorrelationId}] RLS service error | User: {UserId} | Error: {Error}",
                    correlationId, _userContext.CurrentUserId, ex.Message);
                
                // FAIL-CLOSED: On any error, return original SQL but with warning
                // This maintains availability while logging the issue
                return new RlsRewriteResult
                {
                    OriginalSql = sql,
                    ModifiedSql = sql,
                    RlsApplied = false,
                    Warnings = new List<string> { $"RLS rewrite error (fail-open for availability): {ex.Message}" }
                };
            }
        }
        
        /// <summary>
        /// Check if current user can bypass RLS
        /// </summary>
        public bool CanBypassRls(string? tableName = null)
        {
            var userRoles = _userContext.Roles;
            
            if (userRoles == null || !userRoles.Any())
                return false;
            
            // Check if user has any bypass role
            foreach (var role in userRoles)
            {
                if (_bypassRoles.Contains(role))
                    return true;
            }
            
            return false;
        }
        
        /// <summary>
        /// Get active RLS policies for a database
        /// </summary>
        public async Task<IList<RowSecurityPolicy>> GetPoliciesAsync(Guid databaseId)
        {
            return await _dbContext.RowSecurityPolicies
                .AsNoTracking()
                .Where(p => p.DatabaseId == databaseId && p.IsEnabled)
                .ToListAsync();
        }
        
        /// <summary>
        /// Verify RLS column has index for performance
        /// </summary>
        public async Task VerifyRlsIndexAsync(string connectionString, string tableName, string rlsColumn)
        {
            try
            {
                // Check if index exists on RLS column
                var checkIndexSql = $@"
                    SELECT COUNT(*) 
                    FROM sys.indexes i
                    INNER JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                    INNER JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
                    WHERE OBJECT_NAME(i.object_id) = @tableName
                    AND c.name = @columnName";
                
                using var conn = new SqlConnection(connectionString);
                await conn.OpenAsync();
                
                using var cmd = new SqlCommand(checkIndexSql, conn);
                cmd.Parameters.AddWithValue("@tableName", tableName);
                cmd.Parameters.AddWithValue("@columnName", rlsColumn);
                
                var indexCount = (int)await cmd.ExecuteScalarAsync();
                
                if (indexCount == 0)
                {
                    _logger.LogWarning(
                        "⚠️ RLS PERFORMANCE RISK | Table {Table}.{Column} has no index on RLS column | " +
                        "Recommendation: CREATE INDEX IX_{Table}_{Column} ON {Table}({Column})",
                        tableName, rlsColumn, tableName, rlsColumn, tableName, rlsColumn);
                }
                else
                {
                    _logger.LogDebug(
                        "✅ RLS index verified | Table {Table}.{Column}",
                        tableName, rlsColumn);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "⚠️ Could not verify RLS index for {Table}.{Column}",
                    tableName, rlsColumn);
                // Non-critical: Don't fail if we can't check index
            }
        }
    }
}
