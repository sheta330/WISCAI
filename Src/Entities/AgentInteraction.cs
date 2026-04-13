using System;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// Agent Interactions - Track Communication Between Agents
    /// </summary>
    public class AgentInteraction
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid SessionId { get; set; }
        public Guid FromAgentId { get; set; }
        public Guid ToAgentId { get; set; }
        public string TaskRequest { get; set; } = string.Empty;
        public string? TaskResponse { get; set; }
        public int ExecutionTimeMs { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Navigation
        public AiSession Session { get; set; } = null!;
        public AgentPrompt FromAgent { get; set; } = null!;
        public AgentPrompt ToAgent { get; set; } = null!;
    }
}
