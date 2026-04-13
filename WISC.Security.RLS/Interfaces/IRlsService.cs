using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace WISC.Security.RLS
{
    /// <summary>
    /// Row-Level Security Service - Public Interface
    /// </summary>
    public interface IRlsService
    {
        /// <summary>
        /// Apply RLS filters to SQL query using database policies
        /// </summary>
        Task<RlsRewriteResult> ApplyRlsAsync(string sql, Guid databaseId);

        /// <summary>
        /// Apply RLS directly with explicit tenant (no DB lookup)
        /// </summary>
        RlsRewriteResult ApplyRlsDirect(string sql, Guid tenantId, RlsPolicy policy);

        /// <summary>
        /// Check if current user can bypass RLS
        /// </summary>
        bool CanBypassRls(string? tableName = null);

        /// <summary>
        /// Get active RLS policies for database
        /// </summary>
        Task<IReadOnlyList<RlsPolicy>> GetPoliciesAsync(Guid databaseId);

        /// <summary>
        /// Validate RLS coverage for SQL
        /// </summary>
        RlsValidationResult ValidateCoverage(string sql, IReadOnlyList<RlsPolicy> policies);
    }

    /// <summary>
    /// SQL Parser Interface - Extract metadata from SQL
    /// </summary>
    public interface ISqlParser
    {
        ParsedSqlResult Parse(string sql);
        IReadOnlyList<string> ExtractTableNames(string sql);
        SqlOperationType DetectOperationType(string sql);
        bool HasComplexStructure(string sql);
        string? ExtractWhereClause(string sql);
        IReadOnlyList<JoinClause> ExtractJoins(string sql);
    }

    /// <summary>
    /// Tenant Injector Interface - Manual injection
    /// </summary>
    public interface ITenantInjector
    {
        string InjectIntoTable(string sql, string tableName, string tenantColumn, Guid tenantId);
        string InjectIntoTables(string sql, IEnumerable<string> tableNames, string tenantColumn, Guid tenantId);
        string InjectIntoAllTables(string sql, string tenantColumn, Guid tenantId);
        string InjectWithPredicate(string sql, Func<string, bool> shouldInject, string tenantColumn, Guid tenantId);
        bool HasExistingTenantFilter(string sql, string tenantColumn, Guid tenantId);
    }

    /// <summary>
    /// Secure SQL Generator Interface
    /// </summary>
    public interface ISecureSqlGenerator
    {
        string BuildSelect(string tableName, IEnumerable<string>? columns, string? whereClause, string? tenantColumn, Guid? tenantId);
        string BuildInsert(string tableName, Dictionary<string, object> values, string? tenantColumn, Guid? tenantId);
        string BuildUpdate(string tableName, Dictionary<string, object> setValues, string? whereClause, string? tenantColumn, Guid? tenantId);
        string BuildDelete(string tableName, string? whereClause, string? tenantColumn, Guid? tenantId);
    }

    /// <summary>
    /// User Context Interface
    /// </summary>
    public interface IUserContext
    {
        Guid UserId { get; }
        Guid? TenantId { get; }
        IReadOnlyList<string> Roles { get; }
    }
}
