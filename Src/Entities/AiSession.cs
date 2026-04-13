using System;
using System.Collections.Generic;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// AI Sessions - Track User Conversations with the AI System
    /// </summary>
    public class AiSession
    {
        public Guid SessionId { get; set; } = Guid.NewGuid();
        public Guid UserId { get; set; }
        public Guid TenantId { get; set; }
        public string OriginalSpeech { get; set; } = string.Empty;
        public string? SharedContext { get; set; } // JSON: discovered entities
        public SessionStatus Status { get; set; } = SessionStatus.ACTIVE;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedAt { get; set; }

        // Navigation
        public ICollection<AgentInteraction> AgentInteractions { get; set; } = new List<AgentInteraction>();
        public ICollection<ExecutionLog> ExecutionLogs { get; set; } = new List<ExecutionLog>();
    }

    public enum SessionStatus
    {
        ACTIVE,
        COMPLETED,
        FAILED,
        CANCELLED
    }
}
