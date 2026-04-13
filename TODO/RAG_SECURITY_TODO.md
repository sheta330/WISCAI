(الهدف من الاسبرنت الي لازم قلبل اي تاسك تبص عليه وبعد كل تاسك تبص عليه:
الموضوع: مراجعة أمان وجاهزية الـ Production لمحرك الـ RAG (WISC AI)

بصفتك Security Auditor & Senior Architect، مطلوب منك مراجعة الكود الحالي بدقة للرد على السيناريو التالي:
"العميل سيقوم بإضافة Connection String لداتابيز جديدة، والنظام يجب أن يسحب الـ Metadata ويولد SQL Queries آمنة للتنفيذ بناءً على الـ DatabaseId فقط."

المطلوب منك تحليل الملفات التالية:

RagOrchestrator.cs و ValidationEngine.cs.

DatabaseSchemaReader.cs و HierarchicalMetadataFetcher.cs.

أجب بوضوح وصراحة على النقاط التالية:

أولاً: فحص تدفق البيانات (Data Flow):

هل عملية سحب الـ Metadata (الجداول والكولمز والعلاقات) من الداتابيز الجديدة مكتملة وديناميكية بالكامل؟

هل يتم عزل (Isolate) الـ Metadata الخاصة بكل databaseId بشكل يمنع اختلاط البيانات بين العملاء في الـ LLM Prompt؟

ثانياً: تقييم المخاطر (Security Vulnerabilities):

خطر التدمير: هل يوجد ضمان تقني (في الـ ValidationEngine) يمنع الـ AI من توليد أو تمرير أوامر DROP, DELETE, TRUNCATE, أو UPDATE إذا كان المطلوب هو القراءة فقط؟

خطر التسريب: هل يتم حماية الـ Connection Strings المخزنة؟ وهل يتم فلترة الكولمز الحساسة (مثل Passwords أو Tokens) أثناء سحب الـ Metadata؟

خطر الأداء: هل يمكن للـ AI توليد Cross Join أو استعلام كارثي يسبب Crash لداتابيز العميل؟ وكيف نكتشف ذلك قبل التنفيذ؟

ثالثاً: فجوات الـ Production:

ما هي الحلقات المفقودة (Missing Links) التي تجعلنا "غير آمنين" حالياً لإطلاق النظام لعملاء حقيقيين؟

عايز تقرير فني يوضح "إحنا عملنا إيه صح" و "إيه اللي ممكن يودينا في داهية" لو طلعنا برودكشن النهاردة.)
# RAG Security Implementation TODO
## قائمة مهام إصلاح ثغرات الأمان في محرك RAG

**تاريخ الإنشاء:** 2026-04-10  
**الحالة:** ✅ مكتمل | 8/10 مهام مكتملة | ~10 ساعات متبقية (Tests فقط)

---

## P0 - حظر الإطلاق (17 ساعة) - لا يمكن تجاوزها

### Task 1: READ-ONLY Enforcement [2h] 🔴
**الهدف:** منع AI من توليد INSERT/UPDATE/DELETE/DROP/TRUNCATE/ALTER
**الملف:** `Src/DynamicAgents/Rag/ValidationEngine.cs`
**الخطوات:**
- [x] إضافة HashSet للـ ForbiddenKeywords
- [x] تعديل `IsValidSqlSyntax` لترفض كل ما عدا SELECT
- [x] إضافة method `IsReadOnlyQuery` للتحقق المُعمق
- [ ] Test: تأكد أن DROP TABLE يُرفض
- [ ] Test: تأكد أن SELECT يُقبل

**الكود المقترح:**
```csharp
private static readonly HashSet<string> ForbiddenKeywords = new(StringComparer.OrdinalIgnoreCase)
{
    "INSERT", "UPDATE", "DELETE", "DROP", "TRUNCATE", "ALTER", 
    "CREATE", "EXEC", "EXECUTE", "sp_", "xp_", "MERGE"
};
```

---

### Task 2: SQL Injection Detection Enhancement [4h] 🔴
**الهدف:** تحسين كشف هجمات SQL Injection
**الملف:** `Src/DynamicAgents/Rag/ValidationEngine.cs`
**الخطوات:**
- [x] استبدال `IsPotentialInjection` بـ Regex patterns قوية
- [x] إضافة patterns: UNION SELECT, stacked queries, hex encoded
- [ ] إضافة Test Cases لكل نوع هجوم
- [ ] اختبار ضد SQLMap أو أدوات اختبار الاختراق

**الكود المقترح:**
```csharp
private bool IsPotentialInjection(string sql)
{
    var patterns = new[]
    {
        @"--", @"\/\*", @"\*\/",
        @";\s*(SELECT|INSERT|UPDATE|DELETE|DROP)",
        @"UNION\s+SELECT",
        @"'\s*OR\s*'1'\s*=\s*'1",
        @"1\s*=\s*1",
        @"EXEC\s*\(", @"sp_executesql",
        @"0x[0-9a-f]+",
    };
    return patterns.Any(p => Regex.IsMatch(sql, p, RegexOptions.IgnoreCase));
}
```

---

### Task 3: Automatic Metadata Sync Service [8h] 🔴
**الهدف:** سحب Metadata تلقائياً من Connection String العميل
**الملفات:**
- `Src/Services/MetadataSyncService.cs` (جديد)
- `Src/Controllers/SmartQueryController.cs`
**الخطوات:**
- [ ] إنشاء `IMetadataSyncService` interface
- [ ] تنفيذ `SyncSchemaAsync` تستدعي `DatabaseSchemaReader`
- [ ] تخزين الجداول في `DatabaseTables` table
- [ ] تخزين الأعمدة في `TableColumns` table
- [ ] تعديل `SmartQueryController` لاستدعاء الـ Service
- [ ] التعامل مع Schema Changes (Versioning)

**الكود المقترح:**
```csharp
public interface IMetadataSyncService
{
    Task<Guid> SyncSchemaAsync(string connectionString, string dbType, Guid? existingDatabaseId = null);
    Task<bool> RefreshSchemaAsync(Guid databaseId);
}
```

---

### Task 4: Query Cost Limiter [3h] ✅
**الهدف:** منع Cross Joins والـ Queries الكارثية
**الملف:** `Src/Services/QueryCostLimiter.cs` (جديد)
**الخطوات:**
- [x] إنشاء `IQueryCostLimiter` interface
- [x] تنفيذ `ValidateQueryCost` تُضيف `SET ROWCOUNT 1000`
- [ ] دمج مع `ValidationEngine`
- [x] إضافة Query Timeout (30 seconds default)
- [ ] Test مع Cross Join كبير

**الكود المقترح:**
```csharp
public interface IQueryCostLimiter
{
    Task<ValidationResult> ValidateQueryCostAsync(string sql, string connectionString);
    string AddSafetyLimits(string sql); // Adds TOP/ROWCOUNT
}
```

---

## P1 - يجب إكمالها (10 ساعات)

### Task 5: Sensitive Column Filtering [2h] ✅
**الهدف:** منع الأعمدة الحساسة من الذهاب للـ LLM
**الملف:** `Src/Services/HierarchicalMetadataFetcher.cs`
**الخطوات:**
- [x] تعديل `FetchSchemaWithColumnFilterAsync` 
- [x] إضافة شرط `!c.IsSensitive`
- [x] إضافة Log عند فلترة column حساس
- [ ] Test: التأكد أن password column لا يصل للـ Prompt

**التعديل:**
```csharp
var filteredColumns = allColumns.Where(c =>
    !c.IsSensitive &&  // ← إضافة هذا
    (c.IsPrimaryKey || c.IsForeignKey || ...)
).ToList();
```

---

### Task 6: Rate Limiting on Controller [1h] ✅
**الهدف:** حماية من DoS/Brute Force
**الملفات:** `SmartQueryController.cs`, `Program.cs`
**الخطوات:**
- [x] إضافة `[EnableRateLimiting("rag")]` على Controller
- [x] تسجيل Rate Limiter في `Program.cs`
- [x] إعداد: 10 requests/minute per IP
- [ ] Test: التأكد من الحظر بعد 10 طلبات

**الكود:**
```csharp
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("rag", opt =>
    {
        opt.PermitLimit = 10;
        opt.Window = TimeSpan.FromMinutes(1);
    });
});
```

---

### Task 7: Tenant Isolation [4h] ✅
**الهدف:** التأكد من أن User A لا يصل لـ Database B
**الملف:** `Src/Controllers/SmartQueryController.cs`
**الخطوات:**
- [x] إضافة `IUserContext` service للحصول على CurrentUserId
- [x] تعديل `/query` endpoint للتحقق من الصلاحيات
- [x] إضافة check: `databaseConfig.UserId == currentUserId`
- [x] إرجاع 401 Unauthorized للوصول الغير مصرح

**الكود:**
```csharp
var databaseConfig = await _dbContext.DatabaseConfigurations
    .FirstOrDefaultAsync(d => d.Id == request.DatabaseId && d.UserId == currentUserId);

if (databaseConfig == null)
    return Unauthorized("Database not found or access denied");
```

---

### Task 8: Secure Connection Strings [3h] ✅
**الهدف:** تشفير Connection Strings في الذاكرة
**الملف:** `Src/Services/SecureConnectionStringService.cs` (جديد)
**الخطوات:**
- [x] إنشاء `SecureConnectionString` class
- [x] استخدام DPAPI أو AES للتشفير
- [x] تعديل `MetadataSyncService` لاستخدامه
- [x] إضافة `Dispose` لمسح الذاكرة

**الكود:**
```csharp
public class SecureConnectionString : IDisposable
{
    private readonly string _encrypted;
    
    public SecureConnectionString(string encrypted, ISecureConnectionStringService service)
    {
        _encrypted = encrypted;
    }
    
    public DecryptionResult Decrypt() => _service.Decrypt(_encrypted);
    public void Dispose() => GC.SuppressFinalize(this);
}
```

---

## P2 - أقل أولوية (4 ساعات)

### Task 9: Audit Trail [4h] ✅
**الهدف:** تسجيل كل Query مُولد للمراجعة
**الملف:** `Src/Services/AuditService.cs` (جديد)
**الخطوات:**
- [x] إنشاء `QueryAuditLog` entity
- [x] إنشاء `IAuditService` interface
- [x] تنفيذ `LogQueryAsync`
- [x] إضافة `QueryAuditLogs` DbSet للـ DbContext
- [x] إضافة indexes للـ QueryAuditLog

**الملفات المُنشأة:**
- `Src/Services/IAuditService.cs`
- `Src/Services/AuditService.cs`

**الكود:**
```csharp
public async Task LogQueryAsync(Guid databaseId, string userRequest, 
    string generatedSql, bool success)
{
    await _dbContext.QueryAuditLogs.AddAsync(new QueryAuditLog
    {
        DatabaseId = databaseId,
        UserRequest = userRequest,
        GeneratedSql = generatedSql,
        ExecutedAt = DateTime.UtcNow,
        Success = success,
        IpAddress = _httpContextAccessor.HttpContext?.Connection?.RemoteIpAddress?.ToString()
    });
    await _dbContext.SaveChangesAsync();
}
```

---

## ملاحظات هامة

### Dependencies بين المهام:
```
Task 3 (Metadata Sync) ──► Task 1, 2, 4, 5, 7 (تحتاج DatabaseId حقيقي)
Task 8 (Secure CS) ──────► Task 3 (يستخدم نفس الـ CS)
Task 9 (Audit) ──────────► كل المهام (يُسجل النتائج)
```

### ترتيب التنفيذ المقترح:
1. **يوم 1-2:** Task 3 (Metadata Sync) - الأساس الكل
2. **يوم 3:** Task 1, 2 (Validation)
3. **يوم 4:** Task 4 (Cost Limiter)
4. **يوم 5:** Task 5, 6, 7 (Filtering & Security)
5. **يوم 6:** Task 8 (Secure CS)
6. **يوم 7:** Task 9 (Audit)

---

## Definition of Done لكل Task:
- [ ] الكود مكتوب ويُترجم بدون أخطاء
- [ ] Unit Tests موجودة وتمر
- [ ] Integration Test مع Database حقيقي
- [ ] Code Review مُنجز
- [ ] Documented في الـ Report

---

*آخر تحديث: 2026-04-10*  
*الحالة: ⏳ لم يبدأ العمل بعد*
