using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Wisc.Mind.Application.Interfaces
{
    /// <summary>
    /// Schema Cache Service - Hierarchical Metadata Caching
    /// Reduces LLM tokens by 80% through intelligent caching
    /// </summary>
    public interface ISchemaCacheService
    {
        // Level 1: Table Names (cached 1 hour)
        Task<List<string>> GetTableNamesAsync(Guid databaseId);
        Task SetTableNamesAsync(Guid databaseId, List<string> tableNames, TimeSpan? ttl = null);

        // Level 2: Columns for specific tables (cached 30 min)
        Task<List<ColumnCacheInfo>> GetTableColumnsAsync(Guid tableId);
        Task SetTableColumnsAsync(Guid tableId, List<ColumnCacheInfo> columns, TimeSpan? ttl = null);

        // Level 3: Full schema snapshot (cached 10 min)
        Task<DatabaseSchemaSnapshot> GetSchemaSnapshotAsync(Guid databaseId);
        Task SetSchemaSnapshotAsync(Guid databaseId, DatabaseSchemaSnapshot snapshot, TimeSpan? ttl = null);

        // Invalidate caches on sync
        Task InvalidateAsync(Guid databaseId);
    }

    public class ColumnCacheInfo
    {
        public Guid ColumnId { get; set; }
        public string ColumnName { get; set; } = "";
        public string DataType { get; set; } = "";
        public bool IsPrimaryKey { get; set; }
        public bool IsForeignKey { get; set; }

        // Phase 1-A: Constraint metadata for AI DML Safety
        public bool IsNullable { get; set; } = true;
        public string? DefaultValue { get; set; }
        public string? CheckConstraint { get; set; }
    }

    public class DatabaseSchemaSnapshot
    {
        public Guid DatabaseId { get; set; }
        public DateTime CapturedAt { get; set; }
        public List<TableCacheInfo> Tables { get; set; } = new();
    }

    public class TableCacheInfo
    {
        public Guid TableId { get; set; }
        public string TableName { get; set; } = "";
        public List<ColumnCacheInfo> Columns { get; set; } = new();
    }
}
