using System;
using System.Collections.Generic;

namespace WISC.Security.RLS
{
    /// <summary>
    /// RLS Policy Definition
    /// </summary>
    public class RlsPolicy
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid DatabaseId { get; set; }
        public string TableName { get; set; } = "";
        public string TenantColumn { get; set; } = "TenantId";
        public bool IsEnabled { get; set; } = true;
        public string TableType { get; set; } = "TenantScoped";
        public List<string> BypassRoles { get; set; } = new() { "SystemAdmin" };
        public bool IndexVerified { get; set; }
    }

    /// <summary>
    /// RLS Rewrite Result
    /// </summary>
    public class RlsRewriteResult
    {
        public string OriginalSql { get; set; } = "";
        public string ModifiedSql { get; set; } = "";
        public bool RlsApplied { get; set; }
        public List<string> ProtectedTables { get; set; } = new();
        public Guid? TenantId { get; set; }
        public List<string> Warnings { get; set; } = new();
    }

    /// <summary>
    /// RLS Validation Result
    /// </summary>
    public class RlsValidationResult
    {
        public bool IsValid { get; set; }
        public List<string> UnprotectedTables { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
    }

    /// <summary>
    /// Parsed SQL Result
    /// </summary>
    public class ParsedSqlResult
    {
        public string OriginalSql { get; set; } = "";
        public SqlOperationType OperationType { get; set; }
        public List<TableReference> Tables { get; set; } = new();
        public List<JoinClause> Joins { get; set; } = new();
        public string? WhereClause { get; set; }
        public bool HasSubqueries { get; set; }
        public bool HasCtes { get; set; }
    }

    /// <summary>
    /// Table Reference
    /// </summary>
    public class TableReference
    {
        public string Name { get; set; } = "";
        public string? Alias { get; set; }
        public TableReferenceType Type { get; set; }
    }

    /// <summary>
    /// Join Clause
    /// </summary>
    public class JoinClause
    {
        public string JoinType { get; set; } = "";
        public string TableName { get; set; } = "";
        public string? Alias { get; set; }
        public string Condition { get; set; } = "";
    }

    /// <summary>
    /// RLS Security Exception
    /// </summary>
    public class RlsSecurityException : Exception
    {
        public RlsSecurityException(string message) : base(message) { }
        public RlsSecurityException(string message, Exception inner) : base(message, inner) { }
    }

    public enum SqlOperationType { Select, Insert, Update, Delete, Merge, Unknown }
    public enum TableReferenceType { Main, Join, Subquery, Cte }
}
