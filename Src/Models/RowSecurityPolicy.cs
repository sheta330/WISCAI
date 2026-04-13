using System;
using System.Collections.Generic;

namespace Wisc.Mind.Models
{
    /// <summary>
    /// CRIT-1: Row-Level Security (RLS) Policy Definition
    /// Defines per-table RLS configuration for tenant isolation
    /// </summary>
    public class RowSecurityPolicy
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        
        /// <summary>
        /// Database ID this policy applies to
        /// </summary>
        public Guid DatabaseId { get; set; }
        
        /// <summary>
        /// Table name (case-insensitive match)
        /// </summary>
        public string TableName { get; set; } = string.Empty;
        
        /// <summary>
        /// Column name for RLS filtering (default: TenantId)
        /// </summary>
        public string RlsColumnName { get; set; } = "TenantId";
        
        /// <summary>
        /// Whether RLS is enabled for this table
        /// </summary>
        public bool IsEnabled { get; set; } = true;
        
        /// <summary>
        /// Table classification type
        /// </summary>
        public RlsTableType TableType { get; set; } = RlsTableType.TenantScoped;
        
        /// <summary>
        /// Roles that can bypass RLS for this table
        /// </summary>
        public List<string> BypassRoles { get; set; } = new();
        
        /// <summary>
        /// Whether index on RLS column has been verified
        /// </summary>
        public bool IndexVerified { get; set; } = false;
        
        /// <summary>
        /// When index was last verified
        /// </summary>
        public DateTime? IndexVerifiedAt { get; set; }
        
        /// <summary>
        /// Creation timestamp
        /// </summary>
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        
        /// <summary>
        /// Last updated timestamp
        /// </summary>
        public DateTime? UpdatedAt { get; set; }
        
        /// <summary>
        /// Optional: Foreign key relationships to other RLS tables
        /// Used for cascading RLS in JOINs
        /// </summary>
        public List<string> RelatedRlsTables { get; set; } = new();
    }
    
    /// <summary>
    /// Table classification for RLS
    /// </summary>
    public enum RlsTableType
    {
        /// <summary>
        /// Table contains tenant-scoped data (Users, Orders, etc.)
        /// MUST have RLS filter injected
        /// </summary>
        TenantScoped,
        
        /// <summary>
        /// Reference data shared across tenants (Countries, Currencies)
        /// NO RLS filter needed
        /// </summary>
        SharedReference,
        
        /// <summary>
        /// System tables (AuditLogs, Config)
        /// Bypass RLS for system operations
        /// </summary>
        System
    }
    
    /// <summary>
    /// RLS Filter Injection Result
    /// </summary>
    public class RlsRewriteResult
    {
        /// <summary>
        /// Modified SQL with RLS filters
        /// </summary>
        public string ModifiedSql { get; set; } = string.Empty;
        
        /// <summary>
        /// Original SQL before modification
        /// </summary>
        public string OriginalSql { get; set; } = string.Empty;
        
        /// <summary>
        /// Whether RLS was actually applied
        /// </summary>
        public bool RlsApplied { get; set; }
        
        /// <summary>
        /// Tables that had RLS filters applied
        /// </summary>
        public List<string> ProtectedTables { get; set; } = new();
        
        /// <summary>
        /// Tenant ID used for filtering
        /// </summary>
        public Guid? TenantId { get; set; }
        
        /// <summary>
        /// Any warnings during rewrite
        /// </summary>
        public List<string> Warnings { get; set; } = new();
    }
}
