# WISC.Data.Audit - Public API Signatures
**Date:** 2026-04-13  
**Module:** WISC.Data.Audit v1.0.0  
**Configuration:** Zero-Configuration (Khaled's Defaults)

---

## 🎯 Public Interfaces Summary

### 1. IAuditPayloadBuilder - Generate JSON Independently

```csharp
public interface IAuditPayloadBuilder
{
    IQueryAuditBuilder StartQuery();
    IActionAuditBuilder StartAction();
    AuditPayload BuildRaw(AuditPayloadValues values);
    IBatchAuditBuilder StartBatch();
}
```

**Fluent Builders:**
```csharp
public interface IQueryAuditBuilder
{
    IQueryAuditBuilder WithUser(Guid userId, string? userName);
    IQueryAuditBuilder WithRequest(string userRequest);
    IQueryAuditBuilder WithGeneratedSql(string sql);
    IQueryAuditBuilder WithIntent(string detectedIntent);
    IQueryAuditBuilder WithResult(bool success, string? errorMessage);
    IQueryAuditBuilder WithTiming(long processingTimeMs);
    IQueryAuditBuilder WithClientInfo(string? ip, string? userAgent);
    IQueryAuditBuilder WithDatabase(Guid? databaseId);
    AuditPayload Build();  // ← Returns JSON-ready payload
}

public interface IActionAuditBuilder
{
    IActionAuditBuilder WithUser(Guid userId, string? userName);
    IActionAuditBuilder WithOperation(string operationType, string tableName);
    IActionAuditBuilder WithSql(string generatedSql);
    IActionAuditBuilder WithAffectedRows(int count);
    IActionAuditBuilder WithBeforeAndAfter(object? beforeState, object? afterState);
    IActionAuditBuilder WithTransaction(Guid transactionId);
    IActionAuditBuilder WithResult(bool success, string? errorMessage);
    IActionAuditBuilder WithTiming(long processingTimeMs);
    IActionAuditBuilder WithRlsInfo(Guid? tenantId, bool rlsApplied);
    AuditPayload Build();  // ← Returns JSON-ready payload
}
```

---

### 2. IOutboxWriter - Save to TransactionOutbox

```csharp
public interface IOutboxWriter
{
    Task<Guid?> WriteAsync(
        DbConnection connection,
        AuditPayload payload,
        CancellationToken cancellationToken);

    Task<Guid?> WriteJsonAsync(
        DbConnection connection,
        string jsonPayload,
        string payloadType,
        CancellationToken cancellationToken);

    Task<Guid?> WriteMinimalAsync(
        DbConnection connection,
        Guid transactionId,
        string userRequest,
        string jsonPayload,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> WriteBatchAsync(
        DbConnection connection,
        BatchAuditPayload batch,
        CancellationToken cancellationToken);
}
```

---

### 3. IAuditService - High-Level Service

```csharp
public interface IAuditService
{
    Task<Guid> LogQueryAsync(
        Guid? databaseId,
        string userRequest,
        string? generatedSql,
        string? detectedIntent,
        bool success,
        string? errorMessage = null,
        long processingTimeMs = 0,
        bool wasRetried = false,
        int retryCount = 0);

    Task<Guid> LogActionAsync(
        Guid? databaseId,
        string userRequest,
        string? generatedSql,
        string? detectedIntent,
        string operationType,
        string tableName,
        int affectedRows,
        RowChangePayload? rowPayload,
        bool success,
        string? transactionId = null,
        string? errorMessage = null,
        long processingTimeMs = 0);

    Task<AuditStatistics> GetStatisticsAsync(DateTime? fromDate = null, DateTime? toDate = null);
}
```

---

## 📦 Data Models

### Core Payload Model

```csharp
public class AuditPayload
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TransactionId { get; set; }
    public Guid? DatabaseId { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string? ClientIp { get; set; }
    public string UserRequest { get; set; } = "";
    public string? GeneratedSql { get; set; }
    public string? DetectedIntent { get; set; }
    public string? OperationType { get; set; }
    public string? TableName { get; set; }
    public int? AffectedRows { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public long ProcessingTimeMs { get; set; }
    public DateTime CreatedAt { get; set; } = KhaledDefaults.GetTimestamp();  // ← UtcNow
    
    public RowChangePayload? RowPayload { get; set; }
    public RlsAuditContext? RlsContext { get; set; }
    public string? ExtensionJson { get; set; }
    
    public string ToJson();  // Serialize to JSON
}
```

### Row Change Payload (for Undo)

```csharp
public class RowChangePayload
{
    public string Operation { get; set; } = "";  // INSERT, UPDATE, DELETE
    public string TableName { get; set; } = "";
    public Dictionary<string, object>? BeforeValues { get; set; }
    public Dictionary<string, object>? AfterValues { get; set; }
    public Dictionary<string, object> PrimaryKeys { get; set; } = new();
    
    public string ToJson();
}
```

---

## ⚙️ Khaled's Defaults (Hardcoded)

```csharp
public static class KhaledDefaults
{
    public const string OutboxTable = "TransactionOutbox";
    public const string AuditTable = "AuditLogs";
    public const string TimestampColumn = "CreatedAt";
    public const string StatusColumn = "Status";
    public const string RetryCountColumn = "RetryCount";
    public const int MaxRetries = 5;
    public const int AlertThreshold = 100;
    
    public static DateTime GetTimestamp() => DateTime.UtcNow;  // ← ALWAYS UTC
}
```

---

## 🚀 Usage Examples

### Example 1: Build JSON Without Saving

```csharp
var builder = new AuditPayloadBuilder();

var payload = builder
    .StartAction()
    .WithUser(Guid.Parse("..."), "john.doe")
    .WithOperation("DELETE", "Orders")
    .WithSql("DELETE FROM Orders WHERE Id = 123")
    .WithAffectedRows(1)
    .WithBeforeAndAfter(
        beforeState: new { Id = 123, Status = "Active" },
        afterState: null)
    .WithResult(true)
    .WithTiming(45)
    .Build();  // ← Just JSON, NOT saved!

// Get JSON string
string json = payload.ToJson();
// Send to external system, log, or save later
```

### Example 2: Save to Outbox (Zero Config)

```csharp
var writer = new OutboxWriter();  // Uses Khaled's defaults

using var connection = new SqlConnection(connectionString);
Guid? outboxId = await writer.WriteAsync(connection, payload);

// Automatically uses:
// • Table: TransactionOutbox
// • Timestamp: CreatedAt = DateTime.UtcNow
// • Status: Pending
```

### Example 3: Save Raw JSON (Flexible)

```csharp
string customJson = "{ \"custom\": \"data\" }";

Guid? id = await writer.WriteJsonAsync(
    connection,
    jsonPayload: customJson,
    payloadType: "CustomAudit");
```

---

## 📊 Project Structure

```
WISC.Data.Audit/
├── WISC.Data.Audit.csproj              # NuGet package config
├── Defaults/
│   └── KhaledDefaults.cs              # Hardcoded defaults
├── Interfaces/
│   └── IAuditService.cs                # All public interfaces
├── Models/
│   └── AuditModels.cs                  # Data models
└── Services/
    ├── AuditPayloadBuilder.cs         # ⭐ JSON generator
    ├── OutboxWriter.cs                # TransactionOutbox writer
    └── AuditService.cs                # High-level service

Total: ~800 lines of production-ready code
```

---

## ✅ Zero-Configuration Promise

**No configuration file needed!**

```csharp
// 1. Create builder (uses defaults)
var builder = new AuditPayloadBuilder();

// 2. Build payload (automatic timestamps)
var payload = builder.StartAction()
    .WithOperation("DELETE", "Orders")
    .Build();

// 3. Save (automatic table name)
var writer = new OutboxWriter();  // Uses TransactionOutbox
await writer.WriteAsync(connection, payload);
```

**Defaults Applied Automatically:**
- ✅ Table: `TransactionOutbox`
- ✅ Timestamp Column: `CreatedAt`
- ✅ Timestamp Value: `DateTime.UtcNow`
- ✅ Status: `Pending`
- ✅ Max Retries: `5`

---

## 📦 NuGet Ready

```xml
<PackageId>WISC.Data.Audit</PackageId>
<Version>1.0.0</Version>
<GeneratePackageOnBuild>true</GeneratePackageOnBuild>
```

**Dependencies:**
- Microsoft.Extensions.Logging.Abstractions (8.0.0)
- System.Data.Common (4.3.0)
- .NET 8.0

**No Entity Framework required!**

---

**STATUS: ✅ READY FOR NUGET UPLOAD**
