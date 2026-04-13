using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Wisc.Mind.DynamicAgents.Core
{
    /// <summary>
    /// واجهة جميع الوكلاء - كل وكيل بيعرف نفسه وقدراته واعتمادياته
    /// </summary>
    public interface IAgent
    {
        /// <summary>
        /// معرف الوكيل الفريد</summary>
        string AgentId { get; }
        
        /// <summary>
        /// اسم الوكيل للعرض</summary>
        string DisplayName { get; }
        
        /// <summary>
        /// وصف قدرات الوكيل</summary>
        string Description { get; }
        
        /// <summary>
        /// الكلمات المفتاحية اللي الوكيل يشتغل لما تظهر في الطلب</summary>
        List<string> Keywords { get; }
        
        /// <summary>
        /// معرفات الوكلاء اللي الوكيل دا يعتمد عليهم</summary>
        List<string> Dependencies { get; }
        
        /// <summary>
        /// الأولوية في التنفيذ (الأرقام الأقل = الأولوية الأعلى)</summary>
        int Priority { get; }

        /// <summary>
        /// هل الوكيل دا قادر يتعامل مع الطلب دا؟</summary>
        Task<bool> CanHandleAsync(AgentRequest request);

        /// <summary>
        /// تنفيذ الوكيل</summary>
        Task<AgentResult> ExecuteAsync(AgentRequest request, AgentContext context);
    }

    /// <summary>
    /// نتيجة تقييم الوكيل للطلب</summary>
    public class AgentEvaluation
    {
        public string AgentId { get; set; }
        public string DisplayName { get; set; }
        public double ConfidenceScore { get; set; } // 0.0 to 1.0
        public List<string> RequiredDependencies { get; set; } = new();
        public string Reasoning { get; set; }
    }

    /// <summary>
    /// طلب الوكيل</summary>
    public class AgentRequest
    {
        public Guid SessionId { get; set; } = Guid.NewGuid();
        public string UserSpeech { get; set; }
        public string Intent { get; set; }
        public Dictionary<string, object> Parameters { get; set; } = new();
        public Dictionary<string, object> Metadata { get; set; } = new();
    }

    /// <summary>
    /// نتيجة تنفيذ الوكيل</summary>
    public class AgentResult
    {
        public bool Success { get; set; }
        public string AgentId { get; set; }
        public Dictionary<string, object> Output { get; set; } = new();
        public List<string> Logs { get; set; } = new();
        public List<string> NextAgentRecommendations { get; set; } = new();
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// السياق المشترك بين جميع الوكلاء</summary>
    public class AgentContext
    {
        public Guid SessionId { get; set; }
        public string OriginalSpeech { get; set; }
        public Dictionary<string, AgentResult> AgentResults { get; set; } = new();
        public Dictionary<string, object> SharedData { get; set; } = new();
        public List<string> ExecutionLog { get; set; } = new();
        
        public void SetData(string key, object value) => SharedData[key] = value;
        public T GetData<T>(string key) => SharedData.TryGetValue(key, out var val) ? (T)val : default;
        public bool HasAgentExecuted(string agentId) => AgentResults.ContainsKey(agentId);
        public AgentResult GetAgentResult(string agentId) => AgentResults.TryGetValue(agentId, out var res) ? res : null;
    }
}
