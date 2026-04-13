using System;

namespace Wisc.Mind.Domain.Entities
{
    public class TableColumn
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid TableId { get; set; }
        public string ColumnName { get; set; } = string.Empty;
        public string DataType { get; set; } = string.Empty;
        public string? ColumnDescription { get; set; }
        public DescriptionSource DescriptionSource { get; set; } = DescriptionSource.Unknown;
        public bool IsPrimaryKey { get; set; }
        public bool IsForeignKey { get; set; }
        public bool IsSensitive { get; set; } = false;

        // Phase 1-A: Constraint Awareness for AI DML Safety
        public bool IsNullable { get; set; } = true;
        public bool IsRequired => !IsNullable && string.IsNullOrEmpty(DefaultValue);
        public string? DefaultValue { get; set; }
        public string? CheckConstraint { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Navigation Properties
        public DatabaseTable Table { get; set; } = null!;
    }
}