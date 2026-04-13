using System;
using System.Collections.Generic;
using System.Linq;
using Wisc.Mind.API.Src.Utility;

namespace Wisc.Mind.DynamicAgents.Managers
{
    /// <summary>
    /// رسالة تواصل بين المدير العام ومديري الجداول
    /// [OBSOLETE] Replaced by RagOrchestrator. Will be removed in v3.0.
    /// </summary>
    [Obsolete("Use RagOrchestrator instead. Will be removed in v3.0.", error: false)]
    public class ManagerMessage
    {
        public Guid MessageId { get; set; } = Guid.NewGuid();
        public Guid SessionId { get; set; }
        public string FromManagerId { get; set; }
        public string ToManagerId { get; set; }
        public ManagerMessageType MessageType { get; set; }
        public string Content { get; set; }
        public Dictionary<string, object> Payload { get; set; } = new();
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    [Obsolete("Use RagOrchestrator instead. Will be removed in v3.0.", error: false)]
    public enum ManagerMessageType
    {
        IntentDiscovery,      // الكشف عن النية
        TableQuery,           // استعلام عن جدول
        CapabilityCheck,      // فحص القدرات
        CollaborationRequest, // طلب تعاون
        DataRequest,          // طلب بيانات
        ResultShare,          // مشاركة نتيجة
        ConfirmationRequest,  // طلب تأكيد
        Error                 // خطأ
    }

    /// <summary>
    /// معلومات قاعدة البيانات كما يراها المدير العام
    /// [OBSOLETE] Replaced by RagOrchestrator. Will be removed in v3.0.
    /// </summary>
    [Obsolete("Use RagOrchestrator instead. Will be removed in v3.0.", error: false)]
    public class DatabaseOverview
    {
        public DatabaseOverview()
        {
            
        }
        public DatabaseOverview(DatabaseOverview database)
        {
            InintModel(database);
            var excluded = new List<string> { "id", "create", "update", "active", "image" , "tenantid" };

            var result = Tables
                .SelectMany(s => s.Columns)
                .Select(c => c.ColumnName)
                .Where(name => !excluded.Contains(name.ToLower())) 
                .ToList();
            var alltablecolumns1 = Tables.Select(s => s.Columns.Select(m => m.ColumnName));
            var alltablecolumns2 = Tables.SelectMany(s => s.Columns.Select(m => m.ColumnName).Where(c => !CustomeMethods.Contains(["id", "Create", "Update", "Active", "Image"], c)));
            var alltablecolumns3 = Tables.Select(s => s.Columns.SelectMany(m => m.ColumnName));
            var alltablecolumns = Tables.SelectMany(s => s.Columns.SelectMany(m => m.ColumnName));
            AllTables = Tables.Select(s => s.Description).ToString()+ Tables.Select(s => s.TableName).ToString();
        }
        private void InintModel(DatabaseOverview database)
        {
            DatabaseId = database.DatabaseId;
            DatabaseName = database.DatabaseName;
            Description = database.Description;
            AllTables = database.AllTables;
            Tables = database.Tables;
            Tables = database.Tables;
            Relationships = database.Relationships;
        }
        public Guid DatabaseId { get; set; }
        public string DatabaseName { get; set; }
        public string Description { get; set; }
        public string AllTables { get; set; }
        public string AllColumns { get; set; }
        public List<TableSummary> Tables { get; set; } = new();
        public List<RelationshipInfo> Relationships { get; set; } = new();
       
    }

    [Obsolete("Use HierarchicalMetadataFetcher instead. Will be removed in v3.0.", error: false)]
    public class TableSummary
    {
        public Guid TableId { get; set; }
        public string TableName { get; set; }
        public string Description { get; set; }
        public bool IsCore { get; set; }
        public List<ColumnSummary> Columns { get; set; } = new();
        public string ManagerId => $"table_manager_{TableName}";
    }

    [Obsolete("Use HierarchicalMetadataFetcher instead. Will be removed in v3.0.", error: false)]
    public class ColumnSummary
    {
        public Guid ColumnId { get; set; }
        public string ColumnName { get; set; }
        public string DataType { get; set; }
        public string Description { get; set; }
        public bool IsPrimaryKey { get; set; }
        public bool IsForeignKey { get; set; }
        public bool IsSensitive { get; set; }
    }

    [Obsolete("Use HierarchicalMetadataFetcher instead. Will be removed in v3.0.", error: false)]
    public class RelationshipInfo
    {
        public Guid RelationshipId { get; set; }
        public string SourceTable { get; set; }
        public string TargetTable { get; set; }
        public string JoinCondition { get; set; }
        public bool IsOptimizedPath { get; set; }
    }

    /// <summary>
    /// قدرات مدير الجدول
    /// [OBSOLETE] Replaced by RagOrchestrator. Will be removed in v3.0.
    /// </summary>
    [Obsolete("Use RagOrchestrator instead. Will be removed in v3.0.", error: false)]
    public class TableCapabilities
    {
        public string TableName { get; set; }
        public List<string> CanAnswerQueries { get; set; } = new();
        public List<string> CanModifyData { get; set; } = new();
        public List<string> RelatedTables { get; set; } = new();
        public Dictionary<string, object> BusinessRules { get; set; } = new();
    }

    /// <summary>
    /// طلب معرفة النية من المستخدم
    /// [OBSOLETE] Replaced by GeminiIntentClassifier. Will be removed in v3.0.
    /// </summary>
    [Obsolete("Use GeminiIntentClassifier instead. Will be removed in v3.0.", error: false)]
    public class IntentDiscoveryRequest
    {
        public string UserSpeech { get; set; }
        public string DatabaseName { get; set; }
        public List<string> AvailableTables { get; set; } = new();
        public Dictionary<string, object> UserContext { get; set; } = new();
    }

    [Obsolete("Use GeminiIntentClassifier instead. Will be removed in v3.0.", error: false)]
    public class IntentDiscoveryResult
    {
        public List<DetectedIntent> Intents { get; set; } = new();
        public List<string> RelevantTables { get; set; } = new();
        public string Confidence { get; set; }
        public string Reasoning { get; set; }
    }

    [Obsolete("Use IntentClassificationResult instead. Will be removed in v3.0.", error: false)]
    public class DetectedIntent
    {
        public string IntentType { get; set; }
        public string TargetTable { get; set; }
        public double Confidence { get; set; }
        public string ExtractedText { get; set; }
        public Dictionary<string, object> Entities { get; set; } = new();
    }

    /// <summary>
    /// خطة التنفيذ
    /// [OBSOLETE] Replaced by RagOrchestrator. Will be removed in v3.0.
    /// </summary>
    [Obsolete("Use RagOrchestrator instead. Will be removed in v3.0.", error: false)]
    public class ExecutionPlan
    {
        public Guid PlanId { get; set; } = Guid.NewGuid();
        public Guid SessionId { get; set; }
        public string OriginalSpeech { get; set; }
        public List<PlanStep> Steps { get; set; } = new();
        public List<string> InvolvedTables { get; set; } = new();
        public bool RequiresConfirmation { get; set; } = true;
    }

    [Obsolete("Use RagOrchestrator instead. Will be removed in v3.0.", error: false)]
    public class PlanStep
    {
        public int StepOrder { get; set; }
        public string ManagerId { get; set; }
        public string TableName { get; set; }
        public string Action { get; set; }
        public Dictionary<string, object> Parameters { get; set; } = new();
        public List<string> Dependencies { get; set; } = new();
    }

    /// <summary>
    /// نتيجة التعاون بين المديرين
    /// [OBSOLETE] Replaced by RagOrchestrator. Will be removed in v3.0.
    /// </summary>
    [Obsolete("Use RagOrchestrator instead. Will be removed in v3.0.", error: false)]
    public class CollaborationResult
    {
        public Guid SessionId { get; set; }
        public bool Success { get; set; }
        public string FinalSql { get; set; }
        public Dictionary<string, object> DataPreview { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public List<ManagerContribution> Contributions { get; set; } = new();
    }

    [Obsolete("Use RagOrchestrator instead. Will be removed in v3.0.", error: false)]
    public class ManagerContribution
    {
        public string ManagerId { get; set; }
        public string TableName { get; set; }
        public string Contribution { get; set; }
        public int ExecutionTimeMs { get; set; }
    }
}
