// ═══════════════════════════════════════════════════════════════════════════════
// WISC FULL STACK SDK - USAGE EXAMPLES
// Zero-Backend Ready: Frontend developers use with just DLL + connection string
// ═══════════════════════════════════════════════════════════════════════════════

using System;
using System.Threading.Tasks;
using WISC.Security.RLS;
using WISC.Data.Audit;
using WISC.AI.Mind;
using WISC.FullStack.SDK;

namespace WISC.Examples
{
    /// <summary>
    /// Example 1: FRONTEND DEVELOPER - Single line execution
    /// </summary>
    public class FrontendDeveloperExample
    {
        public async Task DemoAsync()
        {
            // 🎯 THE PROMISE: Just 3 lines of code!

            // 1. Initialize (once per app)
            var sdk = await new SdkInitializer().InitializeAsync(
                "Server=mydb;Database=app;User=myuser;Password=mypass;");

            // 2. Create user context (from your auth system)
            var user = new SimpleUserContext(
                userId: Guid.Parse("550e8400-e29b-41d4-a716-446655440000"),
                tenantId: Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8"),
                roles: new[] { "User", "Analyst" });

            // 3. Execute! 🚀
            var result = await sdk.ExecuteVoiceCommandAsync(
                prompt: "Show me all active users in the sales department",
                connectionString: "Server=mydb;Database=app;...",
                userContext: user);

            // That's it! RLS applied automatically, audit logged automatically
            Console.WriteLine($"SQL: {result.SecuredSql}");
            Console.WriteLine($"Rows: {result.Data?.Count ?? 0}");
            Console.WriteLine($"Audit ID: {result.Audit.AuditLogId}");
        }
    }

    /// <summary>
    /// Example 2: SECURITY MODULE ONLY - Manual tenant injection
    /// </summary>
    public class SecurityOnlyExample
    {
        public void Demo()
        {
            // Just the Security package - no AI, no Audit needed
            var parser = new SqlParser();
            var injector = new TenantInjector();
            var generator = new SecureSqlGenerator();

            // Developer wants to manually inject tenant
            string userSql = "SELECT * FROM Orders WHERE Status = 'Active'";
            Guid tenantId = Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

            // Inject tenant into specific table
            string secured = injector.InjectIntoTable(
                sql: userSql,
                tableName: "Orders",
                tenantColumn: "TenantId",
                tenantId: tenantId);

            // Result: "SELECT * FROM Orders WHERE Status = 'Active' AND TenantId = '6ba7b810...'"

            // Or inject into ALL detected tables
            string fullySecured = injector.InjectIntoAllTables(
                sql: "SELECT o.*, c.Name FROM Orders o JOIN Customers c ON o.CustomerId = c.Id",
                tenantColumn: "TenantId",
                tenantId: tenantId);

            // Parse to see what tables were detected
            var parsed = parser.Parse(userSql);
            Console.WriteLine($"Tables: {string.Join(", ", parsed.Tables)}");

            // Generate SQL programmatically
            string generated = generator.BuildSelect(
                tableName: "Orders",
                columns: new[] { "Id", "Total", "Status" },
                whereClause: "Status = 'Active'",
                tenantColumn: "TenantId",
                tenantId: tenantId);
        }
    }

    /// <summary>
    /// Example 3: AUDIT MODULE ONLY - Build JSON without saving
    /// </summary>
    public class AuditOnlyExample
    {
        public async Task DemoAsync()
        {
            // Just the Audit package - no Security, no AI needed
            var payloadBuilder = new AuditPayloadBuilder();
            var outboxWriter = new OutboxWriter();

            // Build audit payload WITHOUT saving
            var payload = payloadBuilder
                .StartAction()
                .WithUser(Guid.NewGuid(), "John Doe")
                .WithOperation("UPDATE", "Orders")
                .WithSql("UPDATE Orders SET Status = 'Shipped' WHERE Id = 123")
                .WithAffectedRows(1)
                .WithBeforeAndAfter(
                    beforeState: new { Status = "Pending" },
                    afterState: new { Status = "Shipped" })
                .WithResult(success: true)
                .WithTiming(45)
                .Build();

            // Now I have the JSON payload - I can:
            // 1. Send to external audit system
            string json = System.Text.Json.JsonSerializer.Serialize(payload);
            await SendToExternalSystem(json);

            // 2. Save to outbox later
            using var connection = new Microsoft.Data.SqlClient.SqlConnection("Server=...");
            Guid? outboxId = await outboxWriter.WriteAsync(connection, payload);

            // 3. Or save raw JSON directly (most flexible)
            Guid? manualId = await outboxWriter.WriteJsonAsync(
                connection,
                jsonPayload: "{ \"custom\": \"data\" }",
                payloadType: "CustomAudit");
        }

        private Task SendToExternalSystem(string json) => Task.CompletedTask;
    }

    /// <summary>
    /// Example 4: AI MODULE ONLY - Generate SQL without DB connection
    /// </summary>
    public class AiOnlyExample
    {
        public async Task DemoAsync()
        {
            // Just the AI package - no database connection needed!
            var sqlGenerator = new SqlGenerator();
            var formatter = new SchemaFormatter();
            var validator = new SqlValidator();

            // Developer provides schema as JSON string
            string rawSchema = @"{
                ""tables"": [
                    {
                        ""name"": ""Orders"",
                        ""columns"": [
                            { ""name"": ""Id"", ""type"": ""int"", ""pk"": true },
                            { ""name"": ""CustomerId"", ""type"": ""int"" },
                            { ""name"": ""Total"", ""type"": ""decimal"" },
                            { ""name"": ""Status"", ""type"": ""varchar"" }
                        ]
                    },
                    {
                        ""name"": ""Customers"",
                        ""columns"": [
                            { ""name"": ""Id"", ""type"": ""int"", ""pk"": true },
                            { ""name"": ""Name"", ""type"": ""varchar"" },
                            { ""name"": ""Email"", ""type"": ""varchar"" }
                        ]
                    }
                ]
            }";

            // Generate SQL from schema + prompt (NO DB CONNECTION!)
            var result = await sqlGenerator.GenerateAsync(
                rawSchemaJson: rawSchema,
                userPrompt: "Show me all orders over $1000 with customer names");

            Console.WriteLine($"Generated: {result.GeneratedSql}");
            // Output: SELECT o.*, c.Name FROM Orders o JOIN Customers c ON o.CustomerId = c.Id WHERE o.Total > 1000

            // Validate without executing
            var validation = validator.ValidateAgainstSchema(
                sql: result.GeneratedSql,
                rawSchemaJson: rawSchema);

            if (validation.IsValid)
            {
                Console.WriteLine("✅ SQL is valid for this schema");
            }

            // Check for dangers
            var dangerCheck = validator.CheckForDangers(result.GeneratedSql);
            if (dangerCheck.HasDangerousOperations)
            {
                Console.WriteLine($"⚠️ Risks: {string.Join(", ", dangerCheck.DetectedRisks)}");
            }

            // Multi-turn conversation
            var conversation = new ConversationManager();
            var context = conversation.StartConversation(rawSchema);

            // First query
            var result1 = await sqlGenerator.GenerateWithContextAsync(
                rawSchema, "Show me customers", context);
            conversation.AddExchange(context, "Show me customers", result1.GeneratedSql);

            // Follow-up (AI knows context from previous exchange)
            var result2 = await sqlGenerator.GenerateWithContextAsync(
                rawSchema, "Only the ones with orders", context);
            // AI understands "ones" refers to "customers" from previous context
        }
    }

    /// <summary>
    /// Example 5: ADVANCED SDK - Builder pattern for complex scenarios
    /// </summary>
    public class AdvancedSdkExample
    {
        public async Task DemoAsync()
        {
            var sdk = await new SdkInitializer().InitializeAsync(
                new SdkConfiguration
                {
                    ConnectionString = "Server=...",
                    Rls = new RlsConfiguration { FailClosed = true },
                    Audit = new AuditConfiguration { Enabled = true }
                });

            // Complex scenario: Skip RLS for admin, custom constraints
            var result = await sdk
                .WithPrompt("Delete all inactive users")
                .WithConnection("Server=...")
                .WithUser(new SimpleUserContext(
                    Guid.NewGuid(),
                    tenantId: null, // Admin has no tenant
                    roles: new[] { "SystemAdmin" })) // Bypass RLS
                .WithRlsOverride(skipRls: false) // But we still want RLS!
                .WithAuditOverride(skipAudit: false)
                .WithConstraints(new ExecutionConstraints
                {
                    ForbiddenOperations = new[] { "DROP", "TRUNCATE" },
                    MaxRowsToReturn = 1000
                })
                .PreviewAsync(); // Dry run first!

            if (result.Risk.Level == RiskLevel.High)
            {
                Console.WriteLine("⚠️ This requires confirmation!");
                return;
            }

            // Now actually execute
            var execResult = await sdk.ExecuteAsync();
        }
    }

    /// <summary>
    /// Simple implementation for examples
    /// </summary>
    public class SimpleUserContext : WISC.FullStack.SDK.IUserContext
    {
        public Guid UserId { get; }
        public Guid? TenantId { get; }
        public System.Collections.Generic.IReadOnlyList<string> Roles { get; }

        public SimpleUserContext(Guid userId, Guid? tenantId, string[] roles)
        {
            UserId = userId;
            TenantId = tenantId;
            Roles = roles;
        }
    }

    // Stub classes for compilation
    public class SdkInitializer : ISdkInitializer
    {
        public Task<ISdkOrchestrator> InitializeAsync(string connectionString) =>
            Task.FromResult<ISdkOrchestrator>(null!);
        public Task<ISdkOrchestrator> InitializeAsync(SdkConfiguration configuration) =>
            Task.FromResult<ISdkOrchestrator>(null!);
        public Task<InitializationStatus> ValidateAsync() =>
            Task.FromResult(new InitializationStatus());
    }

    public class SqlParser : ISqlParser { public ParsedSqlResult Parse(string sql) => null!; public System.Collections.Generic.IReadOnlyList<string> ExtractTableNames(string sql) => null!; public SqlOperationType DetectOperationType(string sql) => default; public bool HasComplexStructure(string sql) => default; public string? ExtractWhereClause(string sql) => null; public System.Collections.Generic.IReadOnlyList<JoinClause> ExtractJoins(string sql) => null!; }
    public class TenantInjector : ITenantInjector { public string InjectIntoTable(string sql, string tableName, string tenantColumn, Guid tenantId) => null!; public string InjectIntoTables(string sql, System.Collections.Generic.IEnumerable<string> tableNames, string tenantColumn, Guid tenantId) => null!; public string InjectIntoAllTables(string sql, string tenantColumn, Guid tenantId) => null!; public string InjectWithPredicate(string sql, Func<string, bool> shouldInject, string tenantColumn, Guid tenantId) => null!; public bool HasExistingTenantFilter(string sql, string tenantColumn, Guid tenantId) => default; }
    public class SecureSqlGenerator : ISecureSqlGenerator { public string BuildSelect(string tableName, System.Collections.Generic.IEnumerable<string>? columns, string? whereClause, string? tenantColumn, Guid? tenantId) => null!; public string BuildInsert(string tableName, System.Collections.Generic.Dictionary<string, object> values, string? tenantColumn, Guid? tenantId) => null!; public string BuildUpdate(string tableName, System.Collections.Generic.Dictionary<string, object> setValues, string? whereClause, string? tenantColumn, Guid? tenantId) => null!; public string BuildDelete(string tableName, string? whereClause, string? tenantColumn, Guid? tenantId) => null!; public string WrapWithTenantCte(string sql, string tenantColumn, Guid tenantId) => null!; }
    public class AuditPayloadBuilder : IAuditPayloadBuilder { public IQueryAuditBuilder StartQuery() => null!; public IActionAuditBuilder StartAction() => null!; public AuditPayload BuildRaw(AuditPayloadValues values) => null!; public IBatchAuditBuilder StartBatch() => null!; }
    public class OutboxWriter : IOutboxWriter { public Task<Guid?> WriteAsync(System.Data.Common.DbConnection connection, AuditPayload payload, System.Threading.CancellationToken cancellationToken) => null!; public Task<Guid?> WriteJsonAsync(System.Data.Common.DbConnection connection, string jsonPayload, string payloadType, System.Threading.CancellationToken cancellationToken) => null!; public Task<Guid?> WriteMinimalAsync(System.Data.Common.DbConnection connection, Guid transactionId, string userRequest, string jsonPayload, System.Threading.CancellationToken cancellationToken) => null!; public Task<System.Collections.Generic.IReadOnlyList<Guid>> WriteBatchAsync(System.Data.Common.DbConnection connection, BatchAuditPayload batch, System.Threading.CancellationToken cancellationToken) => null!; }
    public class SqlGenerator : ISqlGenerator { public Task<SqlGenerationResult> GenerateAsync(string rawSchemaJson, string userPrompt, System.Threading.CancellationToken cancellationToken) => null!; public Task<SqlGenerationResult> GenerateAsync(string rawSchemaJson, string userPrompt, DatabaseType databaseType, System.Threading.CancellationToken cancellationToken) => null!; public Task<SqlGenerationResult> GenerateWithContextAsync(string rawSchemaJson, string userPrompt, ConversationContext context, System.Threading.CancellationToken cancellationToken) => null!; public Task<System.Collections.Generic.IReadOnlyList<SqlGenerationResult>> GenerateBatchAsync(string rawSchemaJson, System.Collections.Generic.IReadOnlyList<string> userPrompts, System.Threading.CancellationToken cancellationToken) => null!; }
    public class SchemaFormatter : ISchemaFormatter { public string FormatForLlm(System.Collections.Generic.IReadOnlyList<TableSchema> tables) => null!; public string FormatWithRelationships(System.Collections.Generic.IReadOnlyList<TableSchema> tables, System.Collections.Generic.IReadOnlyList<RelationshipSchema> relationships) => null!; public string FormatMinimal(System.Collections.Generic.IReadOnlyList<TableSchema> tables) => null!; public string FormatComplete(DatabaseSchema databaseSchema) => null!; public string FormatSubset(System.Collections.Generic.IReadOnlyList<TableSchema> tables, System.Collections.Generic.IReadOnlyList<string> tableNames) => null!; }
    public class SqlValidator : ISqlValidator { public ValidationResult ValidateAgainstSchema(string sql, string rawSchemaJson) => null!; public DangerCheckResult CheckForDangers(string sql) => null!; public ValidationResult ValidateWithRules(string sql, ValidationRules rules) => null!; public string? SuggestCorrection(string sql, ValidationResult validation) => null!; }
    public class ConversationManager : IConversationManager { public ConversationContext StartConversation(string rawSchemaJson) => null!; public void AddExchange(ConversationContext context, string userPrompt, string generatedSql) { } public string BuildContextualPrompt(ConversationContext context, string newUserPrompt) => null!; public ConversationContext Compress(ConversationContext context, int maxTokens) => null!; }

    // Placeholder interfaces for compilation
    public interface IQueryAuditBuilder { IQueryAuditBuilder WithUser(Guid userId, string? userName); IQueryAuditBuilder WithRequest(string userRequest); IQueryAuditBuilder WithGeneratedSql(string sql); IQueryAuditBuilder WithIntent(string detectedIntent); IQueryAuditBuilder WithResult(bool success, string? errorMessage); IQueryAuditBuilder WithTiming(long processingTimeMs); IQueryAuditBuilder WithClientInfo(string? ip, string? userAgent); IQueryAuditBuilder WithDatabase(Guid? databaseId); AuditPayload Build(); }
    public interface IActionAuditBuilder { IActionAuditBuilder WithUser(Guid userId, string? userName); IActionAuditBuilder WithOperation(string operationType, string tableName); IActionAuditBuilder WithSql(string generatedSql); IActionAuditBuilder WithAffectedRows(int count); IActionAuditBuilder WithBeforeAndAfter(object? beforeState, object? afterState); IActionAuditBuilder WithTransaction(Guid transactionId); IActionAuditBuilder WithResult(bool success, string? errorMessage); IActionAuditBuilder WithTiming(long processingTimeMs); IActionAuditBuilder WithRlsInfo(Guid? tenantId, bool rlsApplied); AuditPayload Build(); }
    public interface IBatchAuditBuilder { IBatchAuditBuilder Add(AuditPayload payload); IBatchAuditBuilder AddRange(System.Collections.Generic.IEnumerable<AuditPayload> payloads); BatchAuditPayload Build(); }
}
