# Dynamic Agent Orchestrator - النظام الديناميكي للوكلاء

## 🎯 الفكرة الأساسية

بدل ما يكون عندك 6 وكلاء ثابتين بيشتغلوا ورا بعض، النظام الجديد فيه:

```
┌─────────────────────────────────────────────────────────────┐
│                    USER (Arabic Speech)                     │
└────────────────────┬──────────────────────────────────────────┘
                     │
                     ↓
┌─────────────────────────────────────────────────────────────┐
│  MANAGER (Dynamic Orchestrator)                              │
│  • يشوف الطلب ويفهم المطلوب                                  │
│  • يختار الوكلاء المناسبة ديناميكياً                         │
│  • يحل الاعتماديات بينهم                                     │
│  • يشغلهم بالترتيب الصحيح                                    │
└────────┬────────────────────────────────────────────────────┘
         │
    ┌────┴────┬────────┬────────┬────────┐
    ↓         ↓        ↓        ↓        ↓
┌──────┐ ┌──────┐ ┌──────┐ ┌──────┐ ┌──────┐
│Intent│ │Schema│ │Inv.  │ │SQL   │ │Valid.│
│      │ │      │ │      │ │      │ │      │
└──────┘ └──────┘ └──────┘ └──────┘ └──────┘
    ↑                                  ↑
    └────── كل وكيل يقول مين يحتاج ────┘
```

## 📁 هيكل الملفات الجديد

```
Src/DynamicAgents/
├── Core/
│   ├── IAgent.cs                    ← واجهة جميع الوكلاء
│   ├── AgentRegistry.cs             ← سجل الوكلاء
│   ├── AgentDependencyResolver.cs   ← حل الاعتماديات
│   └── DynamicAgentOrchestrator.cs ← المُدير الرئيسي
├── Agents/
│   └── ExampleAgents.cs             ← أمثلة وكلاء جاهزة
└── Examples/
    └── DynamicOrchestratorExample.cs ← مثال الاستخدام
```

## 🚀 كيفية الاستخدام

### 1. تسجيل وكيل جديد

كل وكيل بيعرف نفسه واعتمادياته:

```csharp
public class MyCustomAgent : IAgent
{
    public string AgentId => "my_agent";
    public string DisplayName => "My Agent";
    public List<string> Keywords => new() { "كلمة", "مفتاحية" };
    public List<string> Dependencies => new() { "intent_analyzer", "schema_analyzer" };
    public int Priority => 5;

    public Task<bool> CanHandleAsync(AgentRequest request)
    {
        // هل الوكيل دا قادر يشتغل على الطلب دا؟
        return Task.FromResult(request.UserSpeech.Contains("كلمة"));
    }

    public Task<AgentResult> ExecuteAsync(AgentRequest request, AgentContext context)
    {
        // جلب بيانات من وكلاء سابقين
        var intents = context.GetData<List<string>>("intents");
        
        // شغل الوكيل
        return Task.FromResult(new AgentResult
        {
            Success = true,
            Output = new Dictionary<string, object> { { "result", "done" } },
            NextAgentRecommendations = new List<string> { "validator" }
        });
    }
}
```

### 2. تشغيل المدير

```csharp
// تسجيل الوكلاء
var registry = new AgentRegistry(logger);
registry.RegisterAgents(
    new IntentAnalyzerAgent(),
    new SchemaAnalyzerAgent(),
    new InvoiceBuilderAgent(),
    new SQLGeneratorAgent(),
    new ValidatorAgent()
);

// إعداد المُدير
var orchestrator = new DynamicAgentOrchestrator(
    registry, 
    new AgentDependencyResolver(), 
    logger
);

// شغل طلب
var request = new AgentRequest { UserSpeech = "سلفت محمد 5000" };
var result = await orchestrator.RunAsync(request);
```

## 🔄 آلية العمل

### 1. التحليل (Analysis)
```
المدير بيسأل كل الوكلاء: "قدر تشتغل على الطلب دا؟"
→ كل وكيل يرد: "أيوه (confidence: 0.85)" أو "لا"
```

### 2. الاختيار (Selection)
```
المدير بيختار الوكلاء اللي confidence > 0.3
```

### 3. حل الاعتماديات (Dependency Resolution)
```
لو وكيل A يعتمد على B وال C:
→ المدير بيضيف B و C للخطة ويرتبهم:
   1. B
   2. C  
   3. A
```

### 4. التنفيذ (Execution)
```
المدير بيشغل الوكلاء بالترتيب:
→ لو وكيل فشل: نكمل أو نوقف حسب الإعدادات
→ لو نجح: نحفظ النتيجة في الـ Context
```

## 📊 مثال: الطلب "سلفت محمد 5000"

```
🔍 Manager analyzing request: "سلفت محمد 5000"

📋 Selected Agents:
   • Intent Analyzer (85%) [no deps]
   • Schema Analyzer (60%) [needs: intent_analyzer]
   • Validator (40%) [needs: intent_analyzer]

📋 Execution Plan:
   1. ⭐ intent_analyzer → No dependencies
   2. 🔗 schema_analyzer → Needs: intent_analyzer
   3. ⭐ validator → Needs: intent_analyzer

🚀 EXECUTING AGENT CHAIN:

▶️  Step 1: Intent Analyzer
   ✅ Intent Analyzer completed
      • intents: ["LOAN"]
      • primary_intent: LOAN
      • detected_contacts: ["محمد"]

▶️  Step 2: Schema Analyzer
   ✅ Schema Analyzer completed
      • relevant_tables: ["Contacts", "LedgerTransactions"]

▶️  Step 3: Validator
   ✅ Validator completed
      • is_valid: True

📊 EXECUTION SUMMARY
   Session: abc-123
   Success: ✅ YES
   Agents: 3
   Time: 45ms
```

## 🎨 إنشاء وكيل ديناميكي

### الوكيل الأدنى (Minimal Agent)

```csharp
public class MinimalAgent : IAgent
{
    public string AgentId => "minimal";
    public string DisplayName => "Minimal Agent";
    public string Description => "وكيل بسيط";
    public List<string> Keywords => new() { "test" };
    public List<string> Dependencies => new();
    public int Priority => 1;

    public Task<bool> CanHandleAsync(AgentRequest request) => Task.FromResult(true);

    public Task<AgentResult> ExecuteAsync(AgentRequest request, AgentContext context)
    {
        return Task.FromResult(new AgentResult 
        { 
            Success = true,
            AgentId = AgentId,
            Output = new Dictionary<string, object> { { "message", "Hello!" } }
        });
    }
}
```

### وكيل معقد (Complex Agent with Dependencies)

```csharp
public class LoanProcessorAgent : IAgent
{
    public string AgentId => "loan_processor";
    public string DisplayName => "💰 Loan Processor";
    public string Description => "يعالج السلف ويحسب الفوائد";
    
    public List<string> Keywords => new() { "سلف", "سلفة", "قرض", "فائدة", "تقسيط" };
    
    // يعتمد على وكلاء تانيين
    public List<string> Dependencies => new() { 
        "intent_analyzer",  // عايز يعرف النية
        "schema_analyzer",  // عايز يعرف جداول الدين
        "contact_resolver"  // عايز يعرف جهة الاتصال
    };
    
    public int Priority => 5;

    public async Task<bool> CanHandleAsync(AgentRequest request)
    {
        var speech = request.UserSpeech?.ToLower() ?? "";
        return speech.Contains("سلف") || speech.Contains("قرض");
    }

    public async Task<AgentResult> ExecuteAsync(AgentRequest request, AgentContext context)
    {
        // جلب نتائج الوكلاء السابقين
        var intents = context.GetData<List<string>>("intents");
        var contacts = context.GetData<List<string>>("contacts");
        var schema = context.GetData<Dictionary<string, object>>("schema_info");
        
        // التحقق من الاعتماديات
        if (intents == null)
            return new AgentResult 
            { 
                Success = false, 
                ErrorMessage = "Missing intent analysis" 
            };

        // معالجة السلفة
        var loanData = ProcessLoan(request, contacts);

        // اقتراح وكلاء تانيين
        var nextAgents = new List<string>();
        if (loanData.HasInstallments)
            nextAgents.Add("installment_scheduler");
        if (loanData.Amount > 10000)
            nextAgents.Add("approval_workflow");

        return new AgentResult
        {
            Success = true,
            AgentId = AgentId,
            Output = new Dictionary<string, object>
            {
                { "loan_principal", loanData.Amount },
                { "interest_rate", loanData.InterestRate },
                { "total_due", loanData.TotalDue }
            },
            NextAgentRecommendations = nextAgents
        };
    }

    private LoanData ProcessLoan(AgentRequest request, List<string> contacts) { /* ... */ }
}
```

## 🔧 إعدادات المُدير

```csharp
var config = new OrchestratorConfiguration
{
    MinimumConfidence = 0.3,    // أقل confidence للقبول
    MaxAgentsPerRequest = 10,   // أقصى عدد وكلاء للطلب
    StopOnFailure = false       // نكمل لو وكيل فشل؟
};

var orchestrator = new DynamicAgentOrchestrator(
    registry, 
    dependencyResolver, 
    logger, 
    config
);
```

## 🎁 الفرق عن النظام القديم

| Aspect | النظام القديم (6 ثابتين) | النظام الجديد (ديناميكي) |
|--------|--------------------------|--------------------------|
| **الوكلاء** | 6 وكلاء ثابتين | غير محدد، يتغير حسب الطلب |
| **الاعتماديات** | ثابتة | كل وكيل يعلن اعتمادياته |
| **التوسع** | أضف وكيل يدوياً | سجل الوكيل ويشتغل اوتوماتيك |
| **الذكاء** | خطوات ثابتة | المدير يقرر مين يشتغل |

## ✅ Status

- ✅ IAgent Interface
- ✅ AgentRegistry (اكتشاف الوكلاء)
- ✅ AgentDependencyResolver (حل الاعتماديات)
- ✅ DynamicAgentOrchestrator (المدير)
- ✅ 5 Example Agents
- ✅ Usage Examples

**جاهز للاستخدام!**
