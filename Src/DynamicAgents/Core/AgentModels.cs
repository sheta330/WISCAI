using System.Collections.Generic;
using System.Linq;

namespace Wisc.Mind.DynamicAgents.Core
{
    /// <summary>
    /// نتيجة تحليل الاحتياجات
    /// [DEPRECATED] Legacy model kept for backward compatibility during RAG migration
    /// </summary>
    public class AgentNeedsAnalysis
    {
        public List<AgentNeed> DetectedNeeds { get; set; } = new();
        public List<string> MissingCapabilities { get; set; } = new();
        public List<AgentNeed> AgentsToCreate { get; set; } = new();
        public bool CanCreateDynamically { get; set; } = true;

        public bool NeedsNewAgents => AgentsToCreate.Any();
    }

    /// <summary>
    /// احتياج لوكيل محدد
    /// [DEPRECATED] Legacy model kept for backward compatibility during RAG migration
    /// </summary>
    public class AgentNeed
    {
        public string RequiredAgentType { get; set; }
        public List<string> Keywords { get; set; } = new();
        public string Description { get; set; }
        public List<string> Dependencies { get; set; } = new();
        public int Priority { get; set; }
    }
}
