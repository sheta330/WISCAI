using System;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// Semantic Search Index - Keywords & Synonyms for Natural Language Matching
    /// </summary>
    public class SemanticSearchIndex
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public SemanticTargetType TargetType { get; set; } // DB, TABLE, COLUMN
        public Guid TargetId { get; set; }
        public string Keywords { get; set; } = string.Empty; // Space-separated keywords
        public string? Synonyms { get; set; } // JSON: ["خارجية", "Sundry Expenses"]
        public string? Embedding { get; set; } // Vector embedding as string (for pgvector)
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
    }

    public enum SemanticTargetType
    {
        DB,
        TABLE,
        COLUMN
    }
}
