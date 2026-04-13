# WISC AI - RAG Transformation Implementation Plan
## خطة تحويل WISC AI لمحرك RAG ديناميكي موحد

---

## 🎯 ملخص المشروع (Project Summary)

### احنا بنعمل ايه؟
نحول نظام WISC AI من **Multi-Agent Manager Pattern** (معقد - 7 Agents + DatabaseManager + TableManagers) لـ **Single Generic RAG Engine** (بسيط - محرك واحد ثابت المنطق، ديناميكي المحتوى).

### الفرق الرئيسي:
```
القديم (معقد):                    الجديد (بسيط):
├── 7 Specialized Agents           ├── 1 RagOrchestrator
├── DatabaseManager                ├── MetadataContextBuilder
│   └── TableManager (لكل جدول)    ├── CommandGenerator (LLM-based)
│       └── SQL Static             └── ValidationEngine
└── Keyword Matching

المشكلة: كل جدول له Manager        الحل: LLM يفهم السياق من Metadata
独立 منطق لكل جدول                 منطق واحد ثابت للكل
```

### الهدف النهائي:
- ✅ محرك RAG واحد يفهم أي سؤال عربي ويولد SQL صحيح
- ✅ Selective Metadata Injection (نحقن بس اللي محتاجه)
- ✅ 70% تقليل في التوكنز
- ✅ دعم SQLServer و Oracle تلقائياً
- ✅ Self-Validation قبل رجوع النتيجة

---

## 📁 الهيكل المستهدف (Target Structure)

```
/Src/DynamicAgents/Rag/                    ← المجلد الجديد (الجواهر)
    ├── MetadataContextBuilder.cs          ← يبني الـ Prompt الديناميكي
    ├── CommandGenerator.cs                ← يولد SQL بالـ LLM
    ├── ValidationEngine.cs                ← يفحص SQL قبل التسليم
    ├── RagOrchestrator.cs                 ← المدير الرئيسي الموحد
    └── Interfaces/                          ← الـ Contracts
        ├── IMetadataContextBuilder.cs
        ├── ICommandGenerator.cs
        └── IValidationEngine.cs

/Src/DynamicAgents/Managers/                ← القديم (هيتعمله Obsolete)
    ├── [Obsolete] DatabaseManager.cs
    ├── [Obsolete] TableManager.cs
    └── [Obsolete] ManagerCollaborationOrchestrator.cs
```

---

## 🗓️ المراحل التنفيذية (Implementation Phases)

---

## ✅ المرحلة 1: الأساس (Core Foundation)
**المدة: 3-4 أيام | الهدف: RagOrchestrator يعمل standalone**

### Task 1.1: إنشاء هيكل المجلدات
**الملف:** `folder structure only`
**الاختبار:** تأكد المجلدات موجودة
```bash
dir Src\DynamicAgents\Rag\
# Expected: (empty folder ready)
```

---

### Task 1.2: MetadataContextBuilder - البناء الديناميكي للسياق
**الملف:** `Src/DynamicAgents/Rag/MetadataContextBuilder.cs`
**الوصف:** يأخذ معلومات الجداول والنية ويبني Prompt جاهز للـ LLM

**الدالة المطلوبة:**
```csharp
string BuildContext(IntentClassificationResult intent, 
                   HierarchicalSchema schema, 
                   DatabaseType dbType)
```

**الخروج المتوقع:**
```
Database Type: SQLServer (T-SQL)
User Intent: SALE
Extracted Entities: Contact="أحمد", Product="مياه", Quantity="5"

Relevant Tables:
  Table: LedgerTransactions (Invoices and Sales)
    - Id (int) [PK]
    - ContactId (int) [FK]
    - TotalAmount (decimal)
    
  Table: LedgerTransactionItems (Line items)
    - Id (int) [PK]
    - TransactionId (int) [FK]
    - ProductId (int) [FK]
    - Quantity (int)
    
Possible Joins:
  - LedgerTransactionItems.TransactionId = LedgerTransactions.Id
```

**نقطة التحقق (Test):**
```csharp
[Test]
public void BuildContext_ShouldIncludeDatabaseType()
{
    var builder = new MetadataContextBuilder();
    var result = builder.BuildContext(intent, schema, DatabaseType.SQLServer);
    
    Assert.IsTrue(result.Contains("SQLServer"));
    Assert.IsTrue(result.Contains("T-SQL"));
    Assert.IsTrue(result.Contains("Table:"));
}
```

---

### Task 1.3: CommandGenerator - توليد SQL بالـ LLM
**الملف:** `Src/DynamicAgents/Rag/CommandGenerator.cs`
**الوصف:** يأخذ الـ Prompt ويولد SQL صحيح باستخدام Gemini

**الدالة المطلوبة:**
```csharp
Task<CommandResult> GenerateAsync(string contextPrompt, 
                                   string userSpeech,
                                   DatabaseType dbType)
```

**الخروج المتوقع:**
```csharp
public class CommandResult
{
    public string Sql { get; set; }              // "SELECT * FROM LedgerTransactions..."
    public string Explanation { get; set; }      // "This query retrieves sales..."
    public List<string> Parameters { get; set; } // [@contactId, @productId]
    public bool IsComplexQuery { get; set; }     // true/false
}
```

**نقطة التحقق (Test):**
```csharp
[Test]
public async Task GenerateAsync_ShouldReturnValidSql()
{
    var generator = new CommandGenerator(_llmClientMock.Object);
    var result = await generator.GenerateAsync(prompt, speech, DbType.SQLServer);
    
    Assert.IsNotNull(result.Sql);
    Assert.IsTrue(result.Sql.StartsWith("SELECT") || 
                  result.Sql.StartsWith("INSERT") ||
                  result.Sql.StartsWith("UPDATE"));
    Assert.IsNotEmpty(result.Explanation);
}
```

---

### Task 1.4: ValidationEngine - المراجعة الذاتية
**الملف:** `Src/DynamicAgents/Rag/ValidationEngine.cs`
**الوصف:** يفحص الـ SQL قبل ما يرجع للمستخدم

**الفحوصات المطلوبة:**
1. **Syntax Validation** - SQL صحيح نحوياً؟
2. **SQL Injection Check** - فيه ";'" أو "--" خطرة؟
3. **Table Existence** - الجداول موجودة في Schema؟
4. **Column Existence** - الأعمدة موجودة؟

**الدالة المطلوبة:**
```csharp
Task<ValidationResult> ValidateAsync(string sql, 
                                    HierarchicalSchema schema,
                                    DatabaseType dbType)
```

**الخروج المتوقع:**
```csharp
public class ValidationResult
{
    public bool IsValid { get; set; }
    public List<ValidationError> Errors { get; set; }
    public List<string> Warnings { get; set; }
    public string SuggestedFix { get; set; }  // لو فيه خطأ، اقترح تصحيح
}
```

**نقطة التحقق (Test):**
```csharp
[Test]
public async Task ValidateAsync_ShouldDetectSqlInjection()
{
    var maliciousSql = "SELECT * FROM Users WHERE Id = 1; DROP TABLE Users--";
    var result = await validator.ValidateAsync(maliciousSql, schema, DbType.SQLServer);
    
    Assert.IsFalse(result.IsValid);
    Assert.IsTrue(result.Errors.Any(e => e.Type == ValidationErrorType.SecurityRisk));
}
```

---

### Task 1.5: RagOrchestrator - المدير الموحد
**الملف:** `Src/DynamicAgents/Rag/RagOrchestrator.cs`
**الوصف:** يربط كل اللي فوق في Flow واحد

**الـ Flow المطلوب:**
```
User Speech
    ↓
[1] GeminiIntentClassifier (موجود - استخدمه)
    ↓ (Intent + RequiredTables)
[2] HierarchicalMetadataFetcher (موجود - استخدمه)
    ↓ (Schema)
[3] MetadataContextBuilder (Task 1.2)
    ↓ (Context Prompt)
[4] CommandGenerator (Task 1.3)
    ↓ (SQL)
[5] ValidationEngine (Task 1.4)
    ↓ (Valid SQL)
Return Result
```

**الدالة المطلوبة:**
```csharp
Task<RagResult> ProcessAsync(RagRequest request)
```

**الخروج المتوقع:**
```csharp
public class RagResult
{
    public bool Success { get; set; }
    public string GeneratedSql { get; set; }
    public string Explanation { get; set; }
    public ValidationResult Validation { get; set; }
    public List<string> RelevantTables { get; set; }
    public long ProcessingTimeMs { get; set; }
    public int TokenCount { get; set; }  // مهم لـ efficiency
}
```

**نقطة التحقق (Test):**
```csharp
[Test]
public async Task ProcessAsync_EndToEnd_ShouldGenerateValidSql()
{
    var request = new RagRequest
    {
        Speech = "أحمد اشتري كام كرتونة مياه؟",
        DatabaseId = Guid.NewGuid(),
        DbType = DatabaseType.SQLServer
    };
    
    var result = await orchestrator.ProcessAsync(request);
    
    Assert.IsTrue(result.Success);
    Assert.IsNotNull(result.GeneratedSql);
    Assert.IsTrue(result.Validation.IsValid);
    Assert.IsTrue(result.RelevantTables.Contains("LedgerTransactions"));
}
```

**✅ نجاح المرحلة 1:** تقدر تولد SQL صح من أي سؤال عربي

---

## ✅ المرحلة 2: الربط (Integration)
**المدة: 2-3 أيام | الهدف: API شغال بالـ RAG الجديد**

### Task 2.1: ربط SmartQueryController
**الملف:** `Src/Controllers/SmartQueryController.cs`
**الوصف:** عدل الـ Controller يستخدم `RagOrchestrator` بدلاً من `ManagerCollaborationOrchestrator`

**التعديل المطلوب:**
```csharp
// القديم (معطل مؤقتاً):
// var result = await _orchestrator.ProcessRequestAsync(...);

// الجديد:
var result = await _ragOrchestrator.ProcessAsync(new RagRequest
{
    Speech = request.UserRequest,
    DatabaseId = databaseId,
    DbType = request.DatabaseType
});
```

**نقطة التحقق (Test):**
```bash
curl -X POST http://localhost:5000/api/smartquery/query \
  -H "Content-Type: application/json" \
  -d '{
    "connectionString": "your-connection-string",
    "databaseType": "SQLServer",
    "userRequest": "عايز فواتير اليوم"
  }'

# Expected: 200 OK with valid SQL in response
```

---

### Task 2.2: Parallel Run (تشغيل موازي)
**الملف:** `Src/Controllers/SmartQueryController.cs`
**الوصف:** شغل القديم والجديد مع بعض وقارن النتائج

**التعديل المطلوب:**
```csharp
// شغل الاتنين
var oldResult = await _oldOrchestrator.ProcessRequestAsync(...);
var newResult = await _ragOrchestrator.ProcessAsync(...);

// قارن
_logger.LogInformation($"Old: {oldResult.FinalSql}");
_logger.LogInformation($"New: {newResult.GeneratedSql}");

// رجع الجديد بس في الـ Response
return Ok(newResult);
```

**نقطة التحقق:**
- الـ Logs تظهر الاتنين
- القديم يشتغل، الجديد يشتغل
- مفيش Exception

**✅ نجاح المرحلة 2:** الـ API يرجع SQL صح من RAG الجديد

---

## ✅ المرحلة 3: الذكاء (Intelligence & Efficiency)
**المدة: 3-4 أيام | الهدف: كفاءة عالية (70% تقليل توكنز)**

### Task 3.1: Column-Level Filtering
**الملف:** `Src/Services/HierarchicalMetadataFetcher.cs` (تعديل)
**الوصف:** بعد ما تحدد الجداول، حدد الأعمدة ذات الصلة فقط

**ال Logic المطلوب:**
```csharp
// 1. من الـ Intent، شوف أي أعمدة مذكورة
var mentionedColumns = intent.Entities
    .Where(e => e.Type == EntityType.ColumnMention)
    .Select(e => e.Value)
    .ToList();

// 2. اجلب بس:
//    - Primary Keys (لازمين للـ JOINs)
//    - Foreign Keys (لازمين للـ Relations)
//    - الأعمدة المذكورة في السؤال
//    - الأعمدة الأساسية (Name, Amount, Date)

var relevantColumns = table.Columns.Where(c =>
    c.IsPrimaryKey ||
    c.IsForeignKey ||
    mentionedColumns.Contains(c.ColumnName) ||
    IsCoreColumn(c.ColumnName)  // Name, Amount, Date, etc.
);
```

**نقطة التحقق (Test):**
```csharp
[Test]
public async Task FetchForQueryAsync_ShouldReturnOnlyRelevantColumns()
{
    var speech = "أحمد اشتري كام كرتونة مياه؟";
    var schema = await fetcher.FetchForQueryAsync(dbId, speech);
    
    // Table LedgerTransactions لازم يكون فيه أعمدة قليلة
    var ltTable = schema.Tables.First(t => t.TableName == "LedgerTransactions");
    Assert.IsTrue(ltTable.Columns.Count <= 5);  // PK + FK + ContactId + Amount + Date
}
```

---

### Task 3.2: Extend IntentClassifier
**الملف:** `Src/DynamicAgents/LLM/GeminiIntentClassifier.cs` (تعديل)
**الوصف:** خليه يستخرج أسماء الأعمدة المذكورة في السؤال

**التعديل المطلوب:**
```csharp
public class IntentClassificationResult
{
    // الموجود...
    public List<ExtractedEntity> Entities { get; set; }
    
    // الجديد:
    public List<string> MentionedColumns { get; set; }  // ← أضف دي
    public List<string> RequiredTables { get; set; }
}
```

**عدل الـ Prompt:**
```
// أضف للـ System Prompt:
"Also extract any column names mentioned in the query.
For example: 'كم سعر المنتج' → MentionedColumns: ['Price', 'ProductName']"
```

**✅ نجاح المرحلة 3:** عدد التوكنز < 1500 للـ Query العادي

---

## ✅ المرحلة 4: التخصيص (Database Types)
**المدة: 2-3 أيام | الهدف: دعم SQLServer + Oracle**

### Task 4.1: DatabaseTypeAware Prompt
**الملف:** `Src/DynamicAgents/Rag/MetadataContextBuilder.cs` (تعديل)
**الوصف:** غيّر الـ Prompt حسب نوع الـ Database

**التعديل المطلوب:**
```csharp
private string GetDialectInstructions(DatabaseType dbType)
{
    return dbType switch
    {
        DatabaseType.SQLServer => @"
SQL Dialect: T-SQL (SQL Server)
Rules:
- Use TOP for limits: SELECT TOP 100 ...
- Use [] for identifiers: [TableName]
- Date functions: GETDATE(), DATEADD(day, 1, date)
- String concat: + operator
",
        DatabaseType.Oracle => @"
SQL Dialect: PL/SQL (Oracle)
Rules:
- Use ROWNUM for limits: ... WHERE ROWNUM <= 100
- Use "" for identifiers: ""TableName""
- Date functions: SYSDATE, date + 1
- String concat: || operator
",
        _ => ""
    };
}
```

**نقطة التحقق (Test):**
```csharp
[Test]
public void BuildContext_ForSqlServer_ShouldIncludeTsqlRules()
{
    var context = builder.BuildContext(intent, schema, DatabaseType.SQLServer);
    Assert.IsTrue(context.Contains("T-SQL"));
    Assert.IsTrue(context.Contains("SELECT TOP"));
}

[Test]
public void BuildContext_ForOracle_ShouldIncludePlsqlRules()
{
    var context = builder.BuildContext(intent, schema, DatabaseType.Oracle);
    Assert.IsTrue(context.Contains("PL/SQL"));
    Assert.IsTrue(context.Contains("ROWNUM"));
}
```

---

### Task 4.2: Business Rules Injection
**الملف:** `Src/DynamicAgents/Rag/MetadataContextBuilder.cs` (تعديل)
**الوصف:** اقرأ قواعد العمل من `LearningRepo` وحقنها في الـ Context

**التعديل المطلوب:**
```csharp
// في دالة BuildContext:
var businessRules = await _learningRepo
    .GetRulesForIntentAsync(intent.PrimaryIntent);

sb.AppendLine("Business Rules to Follow:");
foreach (var rule in businessRules)
{
    sb.AppendLine($"  - {rule.Description}");
}
```

**✅ نجاح المرحلة 4:** SQL صحيح لـ SQLServer و Oracle

---

## ✅ المرحلة 5: التنظيف (Cleanup)
**المدة: 2-3 أيام | الهدف: إزالة القديم + تفعيل الجديد**

### Task 5.1: Mark as Obsolete
**الملفات:**
- `Src/DynamicAgents/Managers/DatabaseManager.cs`
- `Src/DynamicAgents/Managers/TableManager.cs`
- `Src/DynamicAgents/Managers/ManagerCollaborationOrchestrator.cs`

**التعديل المطلوب:**
```csharp
[Obsolete("Use RagOrchestrator instead. Will be removed in v3.0.", error: false)]
public class DatabaseManager { ... }
```

---

### Task 5.2: Update DI Registration
**الملف:** `Program.cs`
**الوصف:** سجل الخدمات الجديدة

**التعديل المطلوب:**
```csharp
// الجديد:
builder.Services.AddScoped<IMetadataContextBuilder, MetadataContextBuilder>();
builder.Services.AddScoped<ICommandGenerator, CommandGenerator>();
builder.Services.AddScoped<IValidationEngine, ValidationEngine>();
builder.Services.AddScoped<RagOrchestrator>();

// القديم (عليه Obsolete):
// builder.Services.AddSingleton<ManagerCollaborationOrchestrator>();
// builder.Services.AddSingleton<ManagerFactory>();
```

---

### Task 5.3: Database Migration (لو محتاج)
**الملف:** `TablePrompt` Entity (لو قررت تخزين Prompts لكل جدول)

**الأمر:**
```bash
dotnet ef migrations add AddRagSupport
dotnet ef database update
```

**✅ نجاح المرحلة 5:** `dotnet build` ناجح من غير أخطاء

---

## ✅ المرحلة 6: الاختبار والتأكد (Testing)
**المدة: 3-4 أيام | الهدف: Production Ready**

### Task 6.1: Unit Tests
**الملف:** `Tests/Rag/MetadataContextBuilderTests.cs`
**الاختبارات المطلوبة:**
- BuildContext_ShouldIncludeDatabaseType
- BuildContext_ShouldIncludeTables
- BuildContext_ShouldIncludeRelationships
- BuildContext_ShouldRespectTokenLimit

---

### Task 6.2: Integration Tests
**الملف:** `Tests/Rag/RagOrchestratorTests.cs`
**الاختبارات المطلوبة:**
- ProcessAsync_SimpleQuery_ShouldGenerateSelect
- ProcessAsync_InsertIntent_ShouldGenerateInsert
- ProcessAsync_WithJoins_ShouldGenerateJoin
- ProcessAsync_InvalidQuery_ShouldReturnValidationErrors

---

### Task 6.3: Performance Tests
**الملف:** `Tests/Rag/PerformanceTests.cs`
**المقاييس المطلوبة:**
```csharp
[Test]
public async Task TokenCount_ShouldBeLessThan1500()
{
    var result = await orchestrator.ProcessAsync(request);
    Assert.IsTrue(result.TokenCount < 1500, 
        $"Token count {result.TokenCount} exceeds limit");
}

[Test]
public async Task ProcessingTime_ShouldBeLessThan2Seconds()
{
    var sw = Stopwatch.StartNew();
    var result = await orchestrator.ProcessAsync(request);
    sw.Stop();
    Assert.IsTrue(sw.ElapsedMilliseconds < 2000);
}
```

---

### Task 6.4: End-to-End Tests
**الاختبارات اليدوية:**
```bash
# Test 1: Simple Query
curl -X POST /api/smartquery/query \
  -d '{"userRequest": "كم فاتورة اليوم"}'

# Test 2: Complex Query with Join
curl -X POST /api/smartquery/query \
  -d '{"userRequest": "أحمد اشتري كام كرتونة مياه؟"}'

# Test 3: Oracle Database
curl -X POST /api/smartquery/query \
  -d '{"userRequest": "عايز أرصدة المخزون", "databaseType": "Oracle"}'
```

**✅ نجاح المرحلة 6:** كل الـ Tests ناجحة + Performance أحسن

---

## 📊 ملخص التسكات (Task Summary)

| # | التسك | الملف | المرحلة | الأولوية |
|---|-------|-------|---------|----------|
| 1 | MetadataContextBuilder.cs | `/Rag/` | 1 | 🔴 عالية |
| 2 | CommandGenerator.cs | `/Rag/` | 1 | 🔴 عالية |
| 3 | ValidationEngine.cs | `/Rag/` | 1 | 🔴 عالية |
| 4 | RagOrchestrator.cs | `/Rag/` | 1 | 🔴 عالية |
| 5 | ربط SmartQueryController | `/Controllers/` | 2 | 🔴 عالية |
| 6 | Parallel Run | `/Controllers/` | 2 | 🔴 عالية |
| 7 | Column-Level Filtering | `/Services/` | 3 | 🟡 متوسطة |
| 8 | Extend IntentClassifier | `/LLM/` | 3 | 🟡 متوسطة |
| 9 | DatabaseTypeAware Prompt | `/Rag/` | 4 | 🟡 متوسطة |
| 10 | Business Rules Injection | `/Rag/` | 4 | 🟢 منخفضة |
| 11 | Mark Obsolete | `/Managers/` | 5 | 🔴 عالية |
| 12 | Update DI | `Program.cs` | 5 | 🔴 عالية |
| 13 | Unit Tests | `/Tests/` | 6 | 🔴 عالية |
| 14 | Integration Tests | `/Tests/` | 6 | 🔴 عالية |
| 15 | Performance Tests | `/Tests/` | 6 | 🟡 متوسطة |

---

## 🎯 checklist للمستخدم (Your Checklist)

### قبل ما تبعت لي:
- [ ] اكتب رقم التسك (مثلاً: "Task 1.2")
- [ ] اكتب المشكلة لو فيه (اختياري)
- [ ] اكتب نوع الـ Test اللي عايزه (اختياري)

### مثال على رسالتك:
```
Task: 1.2 (MetadataContextBuilder)
المشكلة: مش عارف أنفذ الدالة BuildContext إزاي
الـ Test المطلوب: Unit test يتأكد إن الـ Prompt بيحتوي على DatabaseType
```

### أنا هرد عليك بـ:
```
- الكود الكامل للتسك
- الـ Test اللي طلبته
- نقطة التحقق اللي بعدها
```

---

## 💡 تذكير سريع (Quick Reminder)

**الهدف النهائي:**
```
سؤال عربي → RAG Engine → SQL صحيح
           (محرك واحد)
```

**الفلسفة:**
- ❌ لا Managers لكل جدول
- ❌ لا Logic static
- ✅ نعم Metadata-driven
- ✅ نعم LLM-based SQL Generation
- ✅ نعم Selective Injection

**المقاييس النجاح:**
- Token Count < 1500
- Processing Time < 2 sec
- Accuracy > 85%

---

## 🚀 ابدأ من هنا

**أول تسك:** Task 1.2 - MetadataContextBuilder.cs
**لما تكون جاهز:** ابعت لي "Task 1.2 Ready" أو "ابدأ Task 1.2"

**ملاحظة:** هذا الملف موجود في `d:\WISC\AI\RAG_IMPLEMENTATION_PLAN.md`
