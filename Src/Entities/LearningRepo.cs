using System;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// Learning Repository - Store Successful Natural Query to SQL Mappings
    /// </summary>
    public class LearningRepo
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string NaturalQuery { get; set; } = string.Empty;
        public string SuccessfulSql { get; set; } = string.Empty;
        public string? ContextSnapshot { get; set; } // JSON: tables used, filters, etc.
        public float ConfidenceScore { get; set; } = 0.0f;
        public int UsageCount { get; set; } = 0;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? LastUsedAt { get; set; }
    }
}
