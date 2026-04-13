using System;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// Agent Prompts - System Prompts for Each Specialized AI Agent
    /// Stored in Database - No File Dependencies
    /// </summary>
    public class AgentPrompt
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string AgentName { get; set; } = string.Empty;           // e.g., "01_intent_classifier"
        public string AgentDisplayName { get; set; } = string.Empty;    // e.g., "Intent Classifier"
        public string Specialization { get; set; } = string.Empty;     // e.g., "NLP Analysis"
        public string SystemPrompt { get; set; } = string.Empty;       // Full prompt content
        public int Version { get; set; } = 1;                            // For versioning
        public string? ModelConfig { get; set; } // JSON: { "model": "gpt-4", "temperature": 0.1 }
        public bool IsActive { get; set; } = true;
        public int ExecutionOrder { get; set; } = 0;                   // Chain order: 1, 2, 3...
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
    }
}
