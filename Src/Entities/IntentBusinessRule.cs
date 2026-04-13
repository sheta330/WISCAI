using System;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// Intent-based Business Rules for RAG context injection
    /// Stores rules dynamically per intent type for domain-agnostic processing
    /// </summary>
    public class IntentBusinessRule
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        
        /// <summary>
        /// The intent name (e.g., "SALE", "PURCHASE", "INVENTORY_QUERY")
        /// </summary>
        public string IntentName { get; set; } = string.Empty;
        
        /// <summary>
        /// Optional: Database context for multi-tenant scenarios
        /// </summary>
        public Guid? DatabaseId { get; set; }
        
        /// <summary>
        /// Tables relevant to this rule context (comma-separated or JSON)
        /// </summary>
        public string? TableContext { get; set; }
        
        /// <summary>
        /// Columns relevant to this rule context (comma-separated or JSON)
        /// </summary>
        public string? ColumnContext { get; set; }
        
        /// <summary>
        /// The actual rule description/instruction for the LLM
        /// </summary>
        public string RuleDescription { get; set; } = string.Empty;
        
        /// <summary>
        /// Rule priority/order for sequencing multiple rules
        /// </summary>
        public int Priority { get; set; } = 0;
        
        /// <summary>
        /// Is this rule active/enabled
        /// </summary>
        public bool IsActive { get; set; } = true;
        
        /// <summary>
        /// Optional: Domain category for grouping (e.g., "Financial", "Inventory", "HR")
        /// </summary>
        public string? DomainCategory { get; set; }
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
        
        // Navigation
        public DatabasesRegistry? Database { get; set; }
    }
}
