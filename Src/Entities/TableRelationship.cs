using System;
using System.Collections.Generic;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// Table Relationships - Optimized Join Paths for AI Query Generation
    /// </summary>
    public class TableRelationship
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid SourceTableId { get; set; }
        public Guid TargetTableId { get; set; }
        public string JoinCondition { get; set; } = string.Empty;
        public bool IsOptimizedPath { get; set; } = true;
        public int UsageCount { get; set; } = 0; // For self-learning
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Navigation Properties
        public DatabaseTable SourceTable { get; set; } = null!;
        public DatabaseTable TargetTable { get; set; } = null!;
    }
}
