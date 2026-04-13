namespace Wisc.Mind.DynamicAgents.Managers
{
    /// <summary>
    /// معلومات schema الجدول
    /// [EXTRACTED] From deleted TableManager.cs - kept for DatabaseSchemaReader compatibility
    /// [OBSOLETE] Replaced by HierarchicalMetadataFetcher. Will be removed in v3.0.
    /// </summary>
    [Obsolete("Use HierarchicalMetadataFetcher instead. Will be removed in v3.0.", error: false)]
    public class TableSchemaInfo
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string TableName { get; set; }
        public string Description { get; set; }
        public bool IsCore { get; set; }
        public List<ColumnSchemaInfo> Columns { get; set; } = new();
    }

    /// <summary>
    /// معلومات schema العمود
    /// [EXTRACTED] From deleted TableManager.cs - kept for DatabaseSchemaReader compatibility
    /// [OBSOLETE] Replaced by HierarchicalMetadataFetcher. Will be removed in v3.0.
    /// </summary>
    [Obsolete("Use HierarchicalMetadataFetcher instead. Will be removed in v3.0.", error: false)]
    public class ColumnSchemaInfo
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string ColumnName { get; set; }
        public string DataType { get; set; }
        public bool IsPrimaryKey { get; set; }
        public bool IsForeignKey { get; set; }
        public bool IsSensitive { get; set; }
        public string Description { get; set; }

        // Phase 1-A: Constraint Awareness for AI DML Safety
        public bool IsNullable { get; set; } = true;
        public bool IsRequired => !IsNullable && string.IsNullOrEmpty(DefaultValue);
        public string? DefaultValue { get; set; }
        public string? CheckConstraint { get; set; }
    }

    /// <summary>
    /// معلومات علاقة بين الجداول
    /// [EXTRACTED] From deleted TableManager.cs - kept for DatabaseSchemaReader compatibility
    /// [OBSOLETE] Replaced by HierarchicalMetadataFetcher. Will be removed in v3.0.
    /// </summary>
    [Obsolete("Use HierarchicalMetadataFetcher instead. Will be removed in v3.0.", error: false)]
    public class TableRelationshipInfo
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string SourceTableName { get; set; }
        public string TargetTableName { get; set; }
        public string JoinCondition { get; set; }
        public bool IsOptimizedPath { get; set; }
    }
}
