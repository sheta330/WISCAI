using System;
using System.Collections.Generic;

namespace WISC.Security.RLS
{
    /// <summary>
    /// WISC.Security.RLS - Row-Level Security Engine
    /// Granular functions for SQL parsing, tenant injection, and rewriting
    /// </summary>

    // ═════════════════════════════════════════════════════════════════
    // 1. SQL PARSER - Extract metadata from any SQL string
    // ═════════════════════════════════════════════════════════════════
    public interface ISqlParser
    {
        /// <summary>
        /// Parse any SQL and extract table references
        /// </summary>
        ParsedSqlResult Parse(string sql);

        /// <summary>
        /// Extract just the table names (lightweight)
        /// </summary>
        IReadOnlyList<string> ExtractTableNames(string sql);

        /// <summary>
        /// Detect SQL operation type (SELECT, INSERT, UPDATE, DELETE)
        /// </summary>
        SqlOperationType DetectOperationType(string sql);

        /// <summary>
        /// Check if SQL contains subqueries or CTEs
        /// </summary>
        bool HasComplexStructure(string sql);

        /// <summary>
        /// Extract WHERE clause if present
        /// </summary>
        string? ExtractWhereClause(string sql);

        /// <summary>
        /// Extract JOIN clauses
        /// </summary>
        IReadOnlyList<JoinClause> ExtractJoins(string sql);
    }

    // ═════════════════════════════════════════════════════════════════
    // 2. TENANT INJECTOR - Manual tenant injection into ANY SQL
    // ═════════════════════════════════════════════════════════════════
    public interface ITenantInjector
    {
        /// <summary>
        /// Inject TenantId into a single table query
        /// </summary>
        string InjectIntoTable(string sql, string tableName, string tenantColumn, Guid tenantId);

        /// <summary>
        /// Inject TenantId into multiple specific tables
        /// </summary>
        string InjectIntoTables(string sql, IEnumerable<string> tableNames, string tenantColumn, Guid tenantId);

        /// <summary>
        /// Inject TenantId into ALL detected tables
        /// </summary>
        string InjectIntoAllTables(string sql, string tenantColumn, Guid tenantId);

        /// <summary>
        /// Inject with custom logic (predicate-based)
        /// </summary>
        string InjectWithPredicate(string sql, Func<string, bool> shouldInject, string tenantColumn, Guid tenantId);

        /// <summary>
        /// Check if SQL already has tenant filter
        /// </summary>
        bool HasExistingTenantFilter(string sql, string tenantColumn, Guid tenantId);
    }

    // ═════════════════════════════════════════════════════════════════
    // 3. SQL GENERATOR - Build secure SQL programmatically
    // ═════════════════════════════════════════════════════════════════
    public interface ISecureSqlGenerator
    {
        /// <summary>
        /// Build a SELECT with automatic tenant filtering
        /// </summary>
        string BuildSelect(
            string tableName,
            IEnumerable<string>? columns = null,
            string? whereClause = null,
            string? tenantColumn = null,
            Guid? tenantId = null);

        /// <summary>
        /// Build an INSERT with tenant value preset
        /// </summary>
        string BuildInsert(
            string tableName,
            Dictionary<string, object> values,
            string? tenantColumn = null,
            Guid? tenantId = null);

        /// <summary>
        /// Build an UPDATE with tenant filter in WHERE
        /// </summary>
        string BuildUpdate(
            string tableName,
            Dictionary<string, object> setValues,
            string? whereClause = null,
            string? tenantColumn = null,
            Guid? tenantId = null);

        /// <summary>
        /// Build a DELETE with tenant filter in WHERE
        /// </summary>
        string BuildDelete(
            string tableName,
            string? whereClause = null,
            string? tenantColumn = null,
            Guid? tenantId = null);

        /// <summary>
        /// Wrap any SQL with a tenant CTE for complex scenarios
        /// </summary>
        string WrapWithTenantCte(string sql, string tenantColumn, Guid tenantId);
    }

    // ═════════════════════════════════════════════════════════════════
    // 4. RLS ENGINE - High-level orchestration (optional)
    // ═════════════════════════════════════════════════════════════════
    public interface IRlsEngine
    {
        /// <summary>
        /// Full RLS rewrite using policy database
        /// </summary>
        RlsResult ApplyRls(string sql, Guid databaseId, IUserContext userContext);

        /// <summary>
        /// Quick rewrite with explicit tenant (no DB lookup)
        /// </summary>
        RlsResult ApplyRlsDirect(string sql, Guid tenantId, RlsPolicy policy);

        /// <summary>
        /// Check if user can bypass RLS
        /// </summary>
        bool CanBypass(IUserContext userContext, string? tableName = null);

        /// <summary>
        /// Validate that all tables have RLS policies
        /// </summary>
        RlsValidationResult ValidateCoverage(string sql, IEnumerable<RlsPolicy> availablePolicies);
    }

    // ═════════════════════════════════════════════════════════════════
    // DATA MODELS
    // ═════════════════════════════════════════════════════════════════
    public class ParsedSqlResult
    {
        public string OriginalSql { get; set; } = "";
        public SqlOperationType OperationType { get; set; }
        public IReadOnlyList<TableReference> Tables { get; set; } = Array.Empty<TableReference>();
        public IReadOnlyList<JoinClause> Joins { get; set; } = Array.Empty<JoinClause>();
        public string? WhereClause { get; set; }
        public bool HasSubqueries { get; set; }
        public bool HasCtes { get; set; }
    }

    public class TableReference
    {
        public string Name { get; set; } = "";
        public string? Alias { get; set; }
        public TableReferenceType Type { get; set; } // Main, Join, Subquery
    }

    public class JoinClause
    {
        public string Type { get; set; } = ""; // INNER, LEFT, etc.
        public string TableName { get; set; } = "";
        public string Condition { get; set; } = "";
    }

    public class RlsResult
    {
        public string OriginalSql { get; set; } = "";
        public string RewrittenSql { get; set; } = "";
        public bool WasModified { get; set; }
        public IReadOnlyList<string> ProtectedTables { get; set; } = Array.Empty<string>();
        public Guid? AppliedTenantId { get; set; }
        public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();
    }

    public class RlsPolicy
    {
        public string TableName { get; set; } = "";
        public string TenantColumn { get; set; } = "TenantId";
        public bool IsEnabled { get; set; } = true;
        public IReadOnlyList<string> BypassRoles { get; set; } = Array.Empty<string>();
    }

    public class RlsValidationResult
    {
        public bool IsValid { get; set; }
        public IReadOnlyList<string> UnprotectedTables { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();
    }

    public interface IUserContext
    {
        Guid UserId { get; }
        Guid? TenantId { get; }
        IReadOnlyList<string> Roles { get; }
    }

    public enum SqlOperationType { Select, Insert, Update, Delete, Merge, Unknown }
    public enum TableReferenceType { Main, Join, Subquery, Cte }
}
