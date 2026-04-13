# RAG Security Audit Report - WISC AI
## تقرير مراجعة أمان محرك RAG

**تاريخ المراجعة:** 2026-04-10  
**المراجع:** Security Auditor & Senior Architect  
**حالة النظام:** ❌ غير جاهز للـ Production

---

## جدول المشاكل والحلول

| # | المشكلة | الخطورة | الملف | السطر | الحل المقترح | الأولوية | الوقت المقدر |
|---|---------|---------|-------|-------|--------------|----------|--------------|
| 1 | **لا يوجد فصل بين READ/WRITE** - الـ AI يستطيع توليد INSERT/UPDATE/DELETE/DROP | 🔴 قاتل | `ValidationEngine.cs` | 67-72 | تعديل `IsValidSqlSyntax` لترفض كل شيء ما عدا SELECT | P0 - حظر إطلاق | 2 ساعات |
| 2 | **Connection String العميل لا يُستخدم** لسحب Metadata | 🔴 قاتل | `SmartQueryController.cs` + `HierarchicalMetadataFetcher.cs` | 114-119 | إنشاء `MetadataSyncService` يسحب Schema تلقائياً عند أول طلب | P0 - حظر إطلاق | 8 ساعات |
| 3 | **لا يوجد Query Cost Limiter** - Cross Joins ممكنة | 🔴 قاتل | `ValidationEngine.cs` | - | إضافة `QueryCostValidator` يُنفذ `EXPLAIN` أو يُضيف `SET ROWCOUNT 1000` | P0 - حظر إطلاق | 4 ساعات |
| 4 | **SQL Injection Detection ضعيف** | 🔴 عالي | `ValidationEngine.cs` | 61-65 | استخدام مكتبة `Microsoft.Data.SqlClient` للـ Parameterized Validation | P0 | 4 ساعات |
| 5 | **الأعمدة الحساسة تذهب للـ LLM** | 🟡 متوسط | `HierarchicalMetadataFetcher.cs` | 232-237 | تعديل `FetchSchemaWithColumnFilterAsync` لترفض الأعمدة `IsSensitive=true` | P1 | 2 ساعات |
| 6 | **لا يوجد Rate Limiting** | 🟡 متوسط | `SmartQueryController.cs` | - | إضافة `[EnableRateLimiting("RagPolicy")]` | P1 | 1 ساعة |
| 7 | **Connection String مكشوف** | 🟡 متوسط | `SmartQueryController.cs` | 87-99 | استخدام `SecureString` + تشفير في الذاكرة | P1 | 3 ساعات |
| 8 | **لا يوجد Tenant Isolation** | 🟡 متوسط | `SmartQueryController.cs` | 77, 116 | التحقق من أن `DatabaseId` موجود في `DatabaseConfigurations` | P1 | 4 ساعات |
| 9 | **لا يوجد Audit Trail** | 🟢 منخفض | `RagOrchestrator.cs` | 36-135 | إضافة `IAuditService` يسجل كل SQL مُولد | P2 | 4 ساعات |
| 10 | **SessionId يُستخدم كـ DatabaseId** | 🔴 عالي | `SmartQueryController.cs` | 77, 116 | فصل الـ Session عن DatabaseId + تخزين DatabaseId في `_sessions` | P0 | 3 ساعات |

---

## تفاصيل الحلول المقترحة

### 1. READ-ONLY Enforcement [P0]
**الملف:** `ValidationEngine.cs`
**التعديل المطلوب:**
```csharp
// إضافة في بداية ValidateAsync:
private static readonly HashSet<string> ForbiddenKeywords = new(StringComparer.OrdinalIgnoreCase)
{
    "INSERT", "UPDATE", "DELETE", "DROP", "TRUNCATE", "ALTER", 
    "CREATE", "EXEC", "EXECUTE", "sp_", "xp_", "MERGE"
};

private bool IsReadOnlyQuery(string sql)
{
    var upper = sql.ToUpper();
    return upper.Trim().StartsWith("SELECT") && 
           !ForbiddenKeywords.Any(kw => upper.Contains(kw));
}
```

---

### 2. Automatic Metadata Sync [P0]
**ملف جديد:** `Services/MetadataSyncService.cs`
**المنطق:**
```csharp
public async Task<Guid> SyncSchemaAsync(string connectionString, string dbType)
{
    // 1. اختبار الاتصال
    // 2. استخدام DatabaseSchemaReader لسحب الجداول والأعمدة
    // 3. تخزين في DatabaseTables/TableColumns
    // 4. إرجاع DatabaseId
}
```
**التعديل في:** `SmartQueryController.cs`:
```csharp
// بدلاً من: DatabaseId = sessionId
var databaseId = await _metadataSync.SyncSchemaAsync(request.ConnectionString, request.DatabaseType);
```

---

### 3. Query Cost Limiter [P0]
**ملف جديد:** `Services/QueryCostLimiter.cs`
```csharp
public ValidationResult ValidateQueryCost(string sql, string connectionString)
{
    // 1. إضافة `SET ROWCOUNT 1000` تلقائياً إذا لم يوجد TOP/LIMIT
    // 2. تنفيذ `EXPLAIN` أو `SET SHOWPLAN_XML ON` قبل التنفيذ الفعلي
    // 3. رفض الـ Queries بتكلفة عالية (Cost > 1000)
}
```

---

### 4. Enhanced SQL Injection Detection [P0]
**في:** `ValidationEngine.cs`
```csharp
private bool IsPotentialInjection(string sql)
{
    var patterns = new[]
    {
        @"--", @"\/\*", @"\*\/",  // Comments
        @";\s*(SELECT|INSERT|UPDATE|DELETE|DROP)",  // Stacked queries
        @"UNION\s+SELECT",  // Union injection
        @"'\s*OR\s*'1'\s*=\s*'1",  // Boolean based
        @"1\s*=\s*1",  // Always true
        @"EXEC\s*\(", @"sp_executesql",  // Dynamic SQL
        @"0x[0-9a-f]+",  // Hex encoded
    };
    return patterns.Any(p => Regex.IsMatch(sql, p, RegexOptions.IgnoreCase));
}
```

---

### 5. Filter Sensitive Columns [P1]
**في:** `HierarchicalMetadataFetcher.cs` السطر 232-237
```csharp
// تعديل الفلترة لاستبعاد الأعمدة الحساسة:
var filteredColumns = allColumns.Where(c =>
    !c.IsSensitive &&  // ← إضافة هذا الشرط
    (c.IsPrimaryKey || 
     c.IsForeignKey || 
     mentionedColumns.Contains(c.ColumnName) || 
     IsCoreColumn(c.ColumnName))
).ToList();
```

---

### 6. Rate Limiting [P1]
**في:** `SmartQueryController.cs`
```csharp
[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting("RagPolicy")]  // ← إضافة
public class SmartQueryController : ControllerBase
```
**في:** `Program.cs`
```csharp
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("RagPolicy", opt =>
    {
        opt.PermitLimit = 10;
        opt.Window = TimeSpan.FromMinutes(1);
    });
});
```

---

### 7. Secure Connection Strings [P1]
**ملف جديد:** `Services/SecureConnectionStringService.cs`
```csharp
public class SecureConnectionString
{
    private readonly byte[] _encryptedBytes;
    
    public SecureConnectionString(string connectionString)
    {
        _encryptedBytes = Encrypt(connectionString);
    }
    
    public string Decrypt() => Decrypt(_encryptedBytes);
    
    public void Dispose() => Array.Clear(_encryptedBytes, 0, _encryptedBytes.Length);
}
```

---

### 8. Tenant Isolation [P1]
**في:** `SmartQueryController.cs`
```csharp
// التحقق من أن الـ DatabaseId موجود ومُصرح للـ User
var databaseConfig = await _dbContext.DatabaseConfigurations
    .FirstOrDefaultAsync(d => d.Id == request.DatabaseId && d.UserId == currentUserId);

if (databaseConfig == null)
    return Unauthorized("Database not found or access denied");
```

---

### 9. Audit Trail [P2]
**ملف جديد:** `Services/AuditService.cs`
```csharp
public async Task LogQueryAsync(Guid databaseId, string userRequest, string generatedSql, bool success)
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

### 10. Fix Session/DatabaseId Confusion [P0]
**في:** `SmartQueryController.cs`
```csharp
private static readonly ConcurrentDictionary<Guid, ConversationSession> _sessions = new();

// Session يجب أن يحتوي على DatabaseId حقيقي:
public class ConversationSession
{
    public Guid SessionId { get; set; }
    public Guid DatabaseId { get; set; }  // ← فصل الـ IDs
    public string ConnectionString { get; set; }
    // ...
}

// الاستخدام:
var session = new ConversationSession
{
    SessionId = Guid.NewGuid(),
    DatabaseId = databaseId,  // ← ID حقيقي من الـ Sync
    ConnectionString = request.ConnectionString
};
_sessions[session.SessionId] = session;
```

---

## خطة العمل المقترحة

### الأسبوع 1: إصلاحات P0 (حظر الإطلاق)
- [ ] يوم 1-2: READ-ONLY Enforcement + SQL Injection Fix
- [ ] يوم 3-4: Automatic Metadata Sync Service
- [ ] يوم 5: Query Cost Limiter

### الأسبوع 2: إصلاحات P1
- [ ] يوم 1: Sensitive Column Filtering
- [ ] يوم 2: Rate Limiting + Tenant Isolation
- [ ] يوم 3-4: Secure Connection Strings

### الأسبوع 3: إصلاحات P2
- [ ] Audit Trail + Testing

---

## ملخص الـ Effort

| الأولوية | عدد المشاكل | الوقت المقدر | حالة |
|----------|-------------|--------------|------|
| P0 | 4 | 17 ساعة | 🔴 يجب إكمالها |
| P1 | 4 | 10 ساعات | 🟡 يجب إكمالها |
| P2 | 2 | 4 ساعات | 🟢 أقل أولوية |
| **الإجمالي** | **10** | **~31 ساعة (~1 أسبوع عمل)** | |

---

## النتيجة النهائية

**قبل الإصلاحات:** ❌ **غير جاهز للـ Production**  
**بعد إصلاحات P0:** ⚠️ **جاهز لـ Beta محدود**  
**بعد إصلاحات P0+P1:** ✅ **جاهز للـ Production**

---

*تم إنشاء هذا التقرير بواسطة Security Auditor*  
*للاستفسار: راجع الملفات المذكورة في الجدول أعلاه*
