using System;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// Business Rules - Validation Rules for Data Integrity
    /// </summary>
    public class BusinessRule
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid DatabaseId { get; set; }
        public string TargetTable { get; set; } = string.Empty;
        public string RuleDescription { get; set; } = string.Empty;
        public RuleSeverity Severity { get; set; } = RuleSeverity.WARNING;
        public string? RuleCondition { get; set; } // SQL condition or expression
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Navigation
        public DatabasesRegistry Database { get; set; } = null!;
    }

    public enum RuleSeverity
    {
        INFO,
        WARNING,
        BLOCK
    }
}
