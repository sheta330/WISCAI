# WISC MIND - NuGet-Ready Libraries: Public Signatures
**Date:** 2026-04-13  
**Phase:** Design Complete - Ready for Implementation

---

## 📦 Package Overview

| Package | Purpose | Dependencies | Lines of Code (Est.) |
|---------|---------|----------------|---------------------|
| **WISC.Security.RLS** | Row-Level Security Engine | None (standalone) | ~800 |
| **WISC.Data.Audit** | Immutable Audit System | None (standalone) | ~600 |
| **WISC.AI.Mind** | Natural Language to SQL | None (standalone) | ~1,200 |
| **WISC.FullStack.SDK** | Master Orchestrator | RLS + Audit + AI | ~400 |

**Total:** ~3,000 lines across 4 focused, independent packages

---

## 1️⃣ WISC.Security.RLS - Public API

### Core Interfaces

```csharp
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// SQL PARSER - Extract metadata from ANY SQL string
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface ISqlParser
{
    ParsedSqlResult Parse(string sql);
    IReadOnlyList<string> ExtractTableNames(string sql);
    SqlOperationType DetectOperationType(string sql);
    bool HasComplexStructure(string sql);
    string? ExtractWhereClause(string sql);
    IReadOnlyList<JoinClause> ExtractJoins(string sql);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// TENANT INJECTOR - Manual injection into ANY SQL
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface ITenantInjector
{
    // Inject into specific table
    string InjectIntoTable(string sql, string tableName, string tenantColumn, Guid tenantId);
    
    // Inject into multiple tables
    string InjectIntoTables(string sql, IEnumerable<string> tableNames, string tenantColumn, Guid tenantId);
    
    // Inject into ALL detected tables
    string InjectIntoAllTables(string sql, string tenantColumn, Guid tenantId);
    
    // Inject with custom logic
    string InjectWithPredicate(string sql, Func<string, bool> shouldInject, string tenantColumn, Guid tenantId);
    
    // Check if already filtered
    bool HasExistingTenantFilter(string sql, string tenantColumn, Guid tenantId);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// SECURE SQL GENERATOR - Build SQL programmatically
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface ISecureSqlGenerator
{
    string BuildSelect(string tableName, IEnumerable<string>? columns, 
        string? whereClause, string? tenantColumn, Guid? tenantId);
    
    string BuildInsert(string tableName, Dictionary<string, object> values,
        string? tenantColumn, Guid? tenantId);
    
    string BuildUpdate(string tableName, Dictionary<string, object> setValues,
        string? whereClause, string? tenantColumn, Guid? tenantId);
    
    string BuildDelete(string tableName, string? whereClause,
        string? tenantColumn, Guid? tenantId);
    
    string WrapWithTenantCte(string sql, string tenantColumn, Guid tenantId);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// RLS ENGINE - High-level orchestration (optional)
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface IRlsEngine
{
    RlsResult ApplyRls(string sql, Guid databaseId, IUserContext userContext);
    RlsResult ApplyRlsDirect(string sql, Guid tenantId, RlsPolicy policy);
    bool CanBypass(IUserContext userContext, string? tableName = null);
    RlsValidationResult ValidateCoverage(string sql, IEnumerable<RlsPolicy> availablePolicies);
}
```

### Data Models

```csharp
public class ParsedSqlResult
{
    public string OriginalSql { get; set; }
    public SqlOperationType OperationType { get; set; }
    public IReadOnlyList<TableReference> Tables { get; set; }
    public IReadOnlyList<JoinClause> Joins { get; set; }
    public string? WhereClause { get; set; }
    public bool HasSubqueries { get; set; }
    public bool HasCtes { get; set; }
}

public class RlsResult
{
    public string OriginalSql { get; set; }
    public string RewrittenSql { get; set; }
    public bool WasModified { get; set; }
    public IReadOnlyList<string> ProtectedTables { get; set; }
    public Guid? AppliedTenantId { get; set; }
    public IReadOnlyList<string> Warnings { get; set; }
}

public class RlsPolicy
{
    public string TableName { get; set; }
    public string TenantColumn { get; set; } = "TenantId";
    public bool IsEnabled { get; set; } = true;
    public IReadOnlyList<string> BypassRoles { get; set; }
}

public interface IUserContext
{
    Guid UserId { get; }
    Guid? TenantId { get; }
    IReadOnlyList<string> Roles { get; }
}

public enum SqlOperationType { Select, Insert, Update, Delete, Merge, Unknown }
public enum TableReferenceType { Main, Join, Subquery, Cte }
```

### Usage Example

```csharp
// Manual tenant injection (granular control)
var injector = new TenantInjector();

string userSql = "SELECT * FROM Orders WHERE Status = 'Active'";
string secured = injector.InjectIntoTable(
    sql: userSql,
    tableName: "Orders", 
    tenantColumn: "TenantId",
    tenantId: Guid.Parse("..."));

// Result: "SELECT * FROM Orders WHERE Status = 'Active' AND TenantId = '...'"
```

---

## 2️⃣ WISC.Data.Audit - Public API

### Core Interfaces

```csharp
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// AUDIT PAYLOAD BUILDER - Generate JSON WITHOUT saving
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface IAuditPayloadBuilder
{
    IQueryAuditBuilder StartQuery();
    IActionAuditBuilder StartAction();
    AuditPayload BuildRaw(AuditPayloadValues values);
    IBatchAuditBuilder StartBatch();
}

// Fluent builder for query audits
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
    AuditPayload Build();  // ← Returns JSON-ready payload, NOT saved!
}

// Fluent builder for action (DML) audits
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
    AuditPayload Build();  // ← Returns JSON-ready payload, NOT saved!
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// OUTBOX WRITER - Save ANY payload to outbox
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface IOutboxWriter
{
    // Save pre-built payload
    Task<Guid?> WriteAsync(DbConnection connection, AuditPayload payload);
    
    // Save raw JSON string directly (most flexible!)
    Task<Guid?> WriteJsonAsync(DbConnection connection, string jsonPayload, string payloadType);
    
    // Minimal write (just essentials)
    Task<Guid?> WriteMinimalAsync(DbConnection connection, Guid transactionId, 
        string userRequest, string jsonPayload);
    
    // Batch write
    Task<IReadOnlyList<Guid>> WriteBatchAsync(DbConnection connection, BatchAuditPayload batch);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// AUDIT RETRIEVER - Query audit logs
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface IAuditRetriever
{
    Task<AuditPayload?> GetByIdAsync(Guid auditId, DbConnection connection);
    
    Task<IReadOnlyList<AuditPayload>> SearchAsync(AuditSearchCriteria criteria, DbConnection connection);
    
    Task<IReadOnlyList<AuditPayload>> GetTransactionTrailAsync(Guid transactionId, DbConnection connection);
    
    Task<IReadOnlyList<AuditPayload>> GetUserActivityAsync(Guid userId, int limit, DbConnection? connection);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// OUTBOX PROCESSOR - Background processing
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface IOutboxProcessor
{
    Task<bool> ProcessOneAsync(DbConnection connection, CancellationToken cancellationToken);
    Task<int> ProcessBatchAsync(DbConnection connection, int batchSize, CancellationToken cancellationToken);
    Task<OutboxStatistics> GetStatisticsAsync(DbConnection connection);
}
```

### Data Models

```csharp
public class AuditPayload
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TransactionId { get; set; }
    public Guid? DatabaseId { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string? ClientIp { get; set; }
    public string UserRequest { get; set; }
    public string? GeneratedSql { get; set; }
    public string? DetectedIntent { get; set; }
    public string? OperationType { get; set; }
    public string? TableName { get; set; }
    public int? AffectedRows { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public long ProcessingTimeMs { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    
    // Row-level payload for undo support
    public RowChangePayload? RowPayload { get; set; }
    
    // RLS context
    public RlsAuditContext? RlsContext { get; set; }
    
    // Raw JSON for extensibility
    public string? ExtensionJson { get; set; }
}

public class RowChangePayload
{
    public string Operation { get; set; }  // INSERT, UPDATE, DELETE
    public string TableName { get; set; }
    public Dictionary<string, object>? BeforeValues { get; set; }
    public Dictionary<string, object>? AfterValues { get; set; }
    public Dictionary<string, object> PrimaryKeys { get; set; }
}

public class OutboxStatistics
{
    public int Pending { get; set; }
    public int Processing { get; set; }
    public int Completed { get; set; }
    public int Failed { get; set; }
    public int DeadLetter { get; set; }
    public int Total { get; }
    public bool RequiresAttention { get; }
}
```

### Usage Example

```csharp
// Build audit payload WITHOUT saving
var builder = new AuditPayloadBuilder();

var payload = builder
    .StartAction()
    .WithUser(Guid.NewGuid(), "John Doe")
    .WithOperation("UPDATE", "Orders")
    .WithSql("UPDATE Orders SET Status = 'Shipped'")
    .WithAffectedRows(5)
    .WithResult(true)
    .Build();

// Option 1: Send to external audit system
string json = JsonSerializer.Serialize(payload);
await SendToExternalSystem(json);

// Option 2: Save to outbox later
var writer = new OutboxWriter();
Guid? outboxId = await writer.WriteAsync(connection, payload);

// Option 3: Save raw JSON directly (most flexible)
Guid? manualId = await writer.WriteJsonAsync(
    connection,
    jsonPayload: "{ \"custom\": \"data\" }",
    payloadType: "CustomAudit");
```

---

## 3️⃣ WISC.AI.Mind - Public API

### Core Interfaces

```csharp
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// SQL GENERATOR - Raw Schema + Prompt = SQL (NO DB CONNECTION!)
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface ISqlGenerator
{
    // 🎯 THE KEY FUNCTION: No DB connection needed!
    Task<SqlGenerationResult> GenerateAsync(
        string rawSchemaJson,    // ← Developer provides this
        string userPrompt,       // ← Natural language
        CancellationToken cancellationToken);
    
    // With database type hint
    Task<SqlGenerationResult> GenerateAsync(
        string rawSchemaJson,
        string userPrompt,
        DatabaseType databaseType,
        CancellationToken cancellationToken);
    
    // With conversation context (multi-turn)
    Task<SqlGenerationResult> GenerateWithContextAsync(
        string rawSchemaJson,
        string userPrompt,
        ConversationContext context,
        CancellationToken cancellationToken);
    
    // Batch generate
    Task<IReadOnlyList<SqlGenerationResult>> GenerateBatchAsync(
        string rawSchemaJson,
        IReadOnlyList<string> userPrompts,
        CancellationToken cancellationToken);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// SCHEMA FORMATTER - Prepare schema for AI consumption
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface ISchemaFormatter
{
    string FormatForLlm(IReadOnlyList<TableSchema> tables);
    string FormatWithRelationships(IReadOnlyList<TableSchema> tables, 
        IReadOnlyList<RelationshipSchema> relationships);
    string FormatMinimal(IReadOnlyList<TableSchema> tables);
    string FormatComplete(DatabaseSchema databaseSchema);
    string FormatSubset(IReadOnlyList<TableSchema> tables, IReadOnlyList<string> tableNames);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// PROMPT ENGINEER - Optimize prompts for better SQL
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface IPromptEngineer
{
    string Enhance(string userPrompt, PromptContext context);
    string BuildFewShot(string userPrompt, IReadOnlyList<ExampleQuery> examples);
    string AddSafetyConstraints(string prompt);
    DetectedIntent DetectIntent(string userPrompt);
    IReadOnlyList<string> ExtractEntities(string userPrompt);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// SQL VALIDATOR - Check SQL before execution
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface ISqlValidator
{
    ValidationResult ValidateAgainstSchema(string sql, string rawSchemaJson);
    DangerCheckResult CheckForDangers(string sql);
    ValidationResult ValidateWithRules(string sql, ValidationRules rules);
    string? SuggestCorrection(string sql, ValidationResult validation);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// CONVERSATION MANAGER - Multi-turn dialogue
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface IConversationManager
{
    ConversationContext StartConversation(string rawSchemaJson);
    void AddExchange(ConversationContext context, string userPrompt, string generatedSql);
    string BuildContextualPrompt(ConversationContext context, string newUserPrompt);
    ConversationContext Compress(ConversationContext context, int maxTokens);
}
```

### Data Models

```csharp
public class SqlGenerationResult
{
    public bool Success { get; set; }
    public string GeneratedSql { get; set; }
    public string? Explanation { get; set; }
    public string DetectedIntent { get; set; }
    public IReadOnlyList<string> ReferencedTables { get; set; }
    public long ProcessingTimeMs { get; set; }
    public string? ErrorMessage { get; set; }
    public ValidationResult? Validation { get; set; }
    public int EstimatedTokenUsage { get; set; }
}

public class DatabaseSchema
{
    public string DatabaseName { get; set; }
    public DatabaseType Type { get; set; }
    public IReadOnlyList<TableSchema> Tables { get; set; }
    public IReadOnlyList<RelationshipSchema> Relationships { get; set; }
}

public class TableSchema
{
    public string Name { get; set; }
    public string? Description { get; set; }
    public IReadOnlyList<ColumnSchema> Columns { get; set; }
    public IReadOnlyList<string> PrimaryKeys { get; set; }
    public IReadOnlyList<IndexSchema> Indexes { get; set; }
}

public class ColumnSchema
{
    public string Name { get; set; }
    public string DataType { get; set; }
    public bool IsNullable { get; set; }
    public bool IsPrimaryKey { get; set; }
    public bool IsForeignKey { get; set; }
    public string? Description { get; set; }
    public object? DefaultValue { get; set; }
}

public class ConversationContext
{
    public Guid ConversationId { get; set; } = Guid.NewGuid();
    public string RawSchemaJson { get; set; }
    public IReadOnlyList<ConversationExchange> Exchanges { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ValidationResult
{
    public bool IsValid { get; set; }
    public IReadOnlyList<string> Errors { get; set; }
    public IReadOnlyList<string> Warnings { get; set; }
}

public class DangerCheckResult
{
    public bool HasDangerousOperations { get; set; }
    public IReadOnlyList<string> DetectedRisks { get; set; }
    public RiskLevel Level { get; set; }
}

public class ValidationRules
{
    public bool ForbidDeleteWithoutWhere { get; set; } = true;
    public bool ForbidUpdateWithoutWhere { get; set; } = true;
    public bool ForbidDropTable { get; set; } = true;
    public bool ForbidTruncate { get; set; } = true;
    public bool RequireTableValidation { get; set; } = true;
}

public enum DatabaseType { SqlServer, PostgreSql, MySql, Oracle, Sqlite }
public enum RiskLevel { None, Low, Medium, High, Critical }
```

### Usage Example

```csharp
// 🎯 NO DATABASE CONNECTION NEEDED!

// Developer provides schema as JSON string
string rawSchema = @"{
    ""tables"": [
        { ""name"": ""Orders"", ""columns"": [...] },
        { ""name"": ""Customers"", ""columns"": [...] }
    ]
}";

// Generate SQL
var generator = new SqlGenerator();
var result = await generator.GenerateAsync(
    rawSchemaJson: rawSchema,
    userPrompt: "Show me all orders over $1000 with customer names");

Console.WriteLine(result.GeneratedSql);
// Output: SELECT o.*, c.Name FROM Orders o 
//         JOIN Customers c ON o.CustomerId = c.Id WHERE o.Total > 1000

// Validate without executing
var validator = new SqlValidator();
var validation = validator.ValidateAgainstSchema(result.GeneratedSql, rawSchema);
```

---

## 4️⃣ WISC.FullStack.SDK - Public API

### Core Interfaces

```csharp
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// MASTER ORCHESTRATOR - The ONE function frontend devs need
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface ISdkOrchestrator
{
    // 🎯 THE SINGLE-LINE FUNCTION 🚀
    Task<VoiceCommandResult> ExecuteVoiceCommandAsync(
        string prompt,              // "Show me active users"
        string connectionString,    // "Server=..."
        IUserContext userContext,  // { UserId, TenantId, Roles }
        VoiceCommandOptions? options,
        CancellationToken cancellationToken);
    
    // With explicit schema (no DB discovery)
    Task<VoiceCommandResult> ExecuteVoiceCommandWithSchemaAsync(
        string prompt,
        string rawSchemaJson,      // Pre-provided schema
        string connectionString,
        IUserContext userContext,
        VoiceCommandOptions? options,
        CancellationToken cancellationToken);
    
    // Preview without executing (dry run)
    Task<VoiceCommandPreview> PreviewVoiceCommandAsync(
        string prompt,
        string connectionString,
        IUserContext userContext,
        CancellationToken cancellationToken);
    
    // Batch execution
    Task<BatchVoiceCommandResult> ExecuteBatchAsync(
        IReadOnlyList<string> prompts,
        string connectionString,
        IUserContext userContext,
        BatchOptions? options,
        CancellationToken cancellationToken);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// BUILDER PATTERN - Step-by-step for complex scenarios
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface IVoiceCommandBuilder
{
    IVoiceCommandBuilder WithPrompt(string prompt);
    IVoiceCommandBuilder WithConnection(string connectionString);
    IVoiceCommandBuilder WithUser(IUserContext userContext);
    IVoiceCommandBuilder WithSchema(string rawSchemaJson);
    IVoiceCommandBuilder WithRlsOverride(bool skipRls, Guid? explicitTenantId);
    IVoiceCommandBuilder WithAuditOverride(bool skipAudit);
    IVoiceCommandBuilder WithConstraints(ExecutionConstraints constraints);
    
    Task<VoiceCommandResult> ExecuteAsync(CancellationToken cancellationToken);
    Task<VoiceCommandPreview> PreviewAsync(CancellationToken cancellationToken);
}

// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// SDK INITIALIZER - One-time setup
// ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
public interface ISdkInitializer
{
    // Minimal setup
    Task<ISdkOrchestrator> InitializeAsync(string connectionString);
    
    // Custom configuration
    Task<ISdkOrchestrator> InitializeAsync(SdkConfiguration configuration);
    
    // Validate setup
    Task<InitializationStatus> ValidateAsync();
}
```

### Data Models

```csharp
public class VoiceCommandResult
{
    public bool Success { get; set; }
    public bool Executed { get; set; }
    public string GeneratedSql { get; set; }
    public string SecuredSql { get; set; }  // With RLS applied
    public string? Explanation { get; set; }
    public IReadOnlyList<Dictionary<string, object>>? Data { get; set; }
    public int? AffectedRows { get; set; }
    
    // Security context
    public SecurityContext Security { get; set; }
    
    // Audit context
    public AuditContext Audit { get; set; }
    
    // Error information
    public string? ErrorMessage { get; set; }
    public string? ErrorCode { get; set; }
    
    // Performance
    public long TotalTimeMs { get; set; }
    public TimingBreakdown Timings { get; set; }
}

public class SecurityContext
{
    public bool RlsApplied { get; set; }
    public Guid? TenantId { get; set; }
    public IReadOnlyList<string> ProtectedTables { get; set; }
    public bool CanBypassRls { get; set; }
}

public class AuditContext
{
    public Guid AuditLogId { get; set; }
    public bool AuditWritten { get; set; }
    public string? AuditWarning { get; set; }
}

public class VoiceCommandOptions
{
    public bool DryRun { get; set; } = false;
    public bool SkipRls { get; set; } = false;
    public bool SkipAudit { get; set; } = false;
    public bool AllowWriteOperations { get; set; } = true;
    public int? MaxRows { get; set; }
    public int? CommandTimeoutSeconds { get; set; }
    public bool RequireConfirmationForDangerous { get; set; } = true;
}

public class SdkConfiguration
{
    public string ConnectionString { get; set; }
    public string? LlmProvider { get; set; }
    public string? LlmApiKey { get; set; }
    public string? DefaultSchemaJson { get; set; }
    public RlsConfiguration Rls { get; set; }
    public AuditConfiguration Audit { get; set; }
}

public class RlsConfiguration
{
    public string TenantColumnName { get; set; } = "TenantId";
    public IReadOnlyList<string> BypassRoles { get; set; } = new[] { "SystemAdmin" };
    public bool FailClosed { get; set; } = true;
}

public class AuditConfiguration
{
    public bool Enabled { get; set; } = true;
    public bool StoreRawSql { get; set; } = true;
    public int MaxRetries { get; set; } = 5;
}
```

### Usage Example

```csharp
// 🎯 ZERO-BACKEND: Just 3 lines!

// 1. Initialize (once)
var sdk = await new SdkInitializer().InitializeAsync("Server=...");

// 2. User context (from your auth system)
var user = new SimpleUserContext(
    userId: Guid.Parse("..."),
    tenantId: Guid.Parse("..."),
    roles: new[] { "User" });

// 3. Execute! 🚀
var result = await sdk.ExecuteVoiceCommandAsync(
    prompt: "Show me all active users in sales",
    connectionString: "Server=...",
    userContext: user);

// That's it! Everything else is automatic:
// ✅ AI generates SQL from natural language
// ✅ RLS injects TenantId automatically  
// ✅ Audit trail recorded immutably
// ✅ Security violations blocked
// ✅ Results returned

Console.WriteLine($"Secured SQL: {result.SecuredSql}");
Console.WriteLine($"Rows: {result.Data?.Count ?? 0}");
Console.WriteLine($"Audit ID: {result.Audit.AuditLogId}");
```

---

## 🔗 Dependency Graph

```
┌─────────────────────────────────────────────────────────────┐
│                  WISC.FullStack.SDK                         │
│              (Depends on all 3 below)                       │
└────────────┬────────────────────────┬───────────────────────┘
             │                        │
    ┌────────▼─────────┐    ┌────────▼─────────┐
    │ WISC.Security.RLS │    │ WISC.Data.Audit  │
    │   (Standalone)    │    │   (Standalone)   │
    └───────────────────┘    └──────────────────┘
             │                        │
             └──────────┬───────────┘
                        │
            ┌───────────▼───────────┐
            │    WISC.AI.Mind       │
            │     (Standalone)      │
            └───────────────────────┘
```

**No Circular Dependencies:**
- Security and Audit can work independently
- AI Mind can work independently
- SDK orchestrates all three but doesn't create coupling

---

## 📊 Granularity Breakdown

| Package | Functions | Avg Lines/Function | Reusability |
|---------|-----------|-------------------|-------------|
| **Security.RLS** | 25+ | ~30 | 95% |
| **Data.Audit** | 20+ | ~25 | 95% |
| **AI.Mind** | 30+ | ~35 | 90% |
| **FullStack.SDK** | 10+ | ~40 | 100% |

**Design Principles:**
- ✅ Small, focused functions (< 50 lines each)
- ✅ Public interfaces for all major operations
- ✅ No hidden coupling between packages
- ✅ Fluent builders for complex operations
- ✅ Raw data in/out for maximum flexibility

---

## 🎯 Zero-Backend Promise

**What Frontend Developers Provide:**
1. **Connection string** to their database
2. **User context** (UserId, TenantId, Roles from their auth)
3. **Prompt** (natural language from user)

**What They Get:**
- 🛡️ Automatic Row-Level Security injection
- 📋 Immutable audit trail (even if AI fails)
- ⚡ All-or-nothing transaction safety
- 🔒 Permission-based access control
- 🤖 Natural language to SQL conversion
- ✅ Validation and danger detection
- 📊 Results in simple format

**Code Required:**
```csharp
// 3 lines. That's it.
var sdk = await new SdkInitializer().InitializeAsync(connectionString);
var user = new SimpleUserContext(userId, tenantId, roles);
var result = await sdk.ExecuteVoiceCommandAsync(prompt, connectionString, user);
```

---

**Status:** ✅ **DESIGN COMPLETE - Ready for Implementation**  
**Next Step:** Compilation and NuGet package creation
