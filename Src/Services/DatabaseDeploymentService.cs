using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// Database Deployment Service - Deploys WISC Schema to PostgreSQL
    /// </summary>
    public class DatabaseDeploymentService
    {
        private readonly ILogger<DatabaseDeploymentService> _logger;

        public DatabaseDeploymentService(ILogger<DatabaseDeploymentService> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Deploy complete WISC schema with connection string
        /// </summary>
        public async Task<DeploymentResult> DeployAsync(string connectionString, string sqlScriptsDirectory = "Src")
        {
            var result = new DeploymentResult();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                _logger.LogInformation("Starting WISC database deployment...");

                // Test connection
                await TestConnectionAsync(connectionString);
                result.Steps.Add("✅ Connection test passed");

                // Create extensions
                await CreateExtensionsAsync(connectionString);
                result.Steps.Add("✅ Extensions created (uuid-ossp, vector)");

                // Create tables
                await CreateTablesAsync(connectionString);
                result.Steps.Add("✅ Tables created");

                // Create indexes
                await CreateIndexesAsync(connectionString);
                result.Steps.Add("✅ Indexes created");

                // Seed data
                await SeedDataAsync(connectionString, sqlScriptsDirectory);
                result.Steps.Add("✅ Seed data inserted");

                stopwatch.Stop();
                result.Success = true;
                result.ExecutionTimeMs = stopwatch.ElapsedMilliseconds;
                result.Message = $"Deployment completed in {stopwatch.ElapsedMilliseconds}ms";

                _logger.LogInformation("WISC database deployment completed successfully");
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                result.Success = false;
                result.ExecutionTimeMs = stopwatch.ElapsedMilliseconds;
                result.Message = $"Deployment failed: {ex.Message}";
                result.Error = ex.ToString();

                _logger.LogError(ex, "WISC database deployment failed");
            }

            return result;
        }

        /// <summary>
        /// Test database connection
        /// </summary>
        public async Task TestConnectionAsync(string connectionString)
        {
            using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();
            
            await using var cmd = new NpgsqlCommand("SELECT version();", conn);
            var version = await cmd.ExecuteScalarAsync();
            
            _logger.LogInformation("Connected to PostgreSQL: {Version}", version);
        }

        /// <summary>
        /// Create PostgreSQL extensions
        /// </summary>
        private async Task CreateExtensionsAsync(string connectionString)
        {
            using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();

            var extensions = new[] { "uuid-ossp", "vector" };
            
            foreach (var ext in extensions)
            {
                try
                {
                    await using var cmd = new NpgsqlCommand($"CREATE EXTENSION IF NOT EXISTS {ext};", conn);
                    await cmd.ExecuteNonQueryAsync();
                    _logger.LogDebug("Extension created: {Extension}", ext);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to create extension: {Extension}", ext);
                }
            }
        }

        /// <summary>
        /// Create all WISC tables
        /// </summary>
        private async Task CreateTablesAsync(string connectionString)
        {
            var sql = @"
-- Core tables
CREATE TABLE IF NOT EXISTS DatabasesRegistry (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    DbName VARCHAR(255) NOT NULL,
    DbType VARCHAR(50) NOT NULL,
    ConnectionString TEXT NOT NULL,
    DbDescription TEXT,
    CreatedAt TIMESTAMP DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS DatabaseTables (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    DatabaseId UUID REFERENCES DatabasesRegistry(Id) ON DELETE CASCADE,
    TableName VARCHAR(255) NOT NULL,
    TableDescription TEXT,
    IsCore BOOLEAN DEFAULT false,
    CreatedAt TIMESTAMP DEFAULT NOW(),
    UpdatedAt TIMESTAMP,
    UNIQUE(DatabaseId, TableName)
);

CREATE TABLE IF NOT EXISTS TableColumns (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    TableId UUID REFERENCES DatabaseTables(Id) ON DELETE CASCADE,
    ColumnName VARCHAR(255) NOT NULL,
    DataType VARCHAR(100) NOT NULL,
    ColumnDescription TEXT,
    IsPrimaryKey BOOLEAN DEFAULT false,
    IsForeignKey BOOLEAN DEFAULT false,
    IsSensitive BOOLEAN DEFAULT false,
    CreatedAt TIMESTAMP DEFAULT NOW(),
    UpdatedAt TIMESTAMP,
    UNIQUE(TableId, ColumnName)
);

CREATE TABLE IF NOT EXISTS TableRelationships (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    SourceTableId UUID REFERENCES DatabaseTables(Id),
    TargetTableId UUID REFERENCES DatabaseTables(Id),
    JoinCondition TEXT NOT NULL,
    IsOptimizedPath BOOLEAN DEFAULT true,
    UsageCount INTEGER DEFAULT 0,
    CreatedAt TIMESTAMP DEFAULT NOW(),
    UpdatedAt TIMESTAMP
);

CREATE TABLE IF NOT EXISTS AgentPrompts (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    AgentName VARCHAR(255) UNIQUE NOT NULL,
    AgentDisplayName VARCHAR(255),
    Specialization TEXT,
    SystemPrompt TEXT NOT NULL,
    Version INTEGER DEFAULT 1,
    ModelConfig JSONB,
    IsActive BOOLEAN DEFAULT true,
    ExecutionOrder INTEGER DEFAULT 0,
    CreatedAt TIMESTAMP DEFAULT NOW(),
    UpdatedAt TIMESTAMP
);

CREATE TABLE IF NOT EXISTS SemanticSearchIndex (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    TargetType VARCHAR(20) NOT NULL,
    TargetId UUID NOT NULL,
    Keywords TEXT,
    Synonyms JSONB,
    Embedding vector(384),
    CreatedAt TIMESTAMP DEFAULT NOW(),
    UpdatedAt TIMESTAMP,
    UNIQUE(TargetType, TargetId)
);

CREATE TABLE IF NOT EXISTS AiSessions (
    SessionId UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    UserId UUID NOT NULL,
    TenantId UUID NOT NULL,
    OriginalSpeech TEXT,
    SharedContext JSONB,
    Status VARCHAR(50) DEFAULT 'ACTIVE',
    CreatedAt TIMESTAMP DEFAULT NOW(),
    CompletedAt TIMESTAMP
);

CREATE TABLE IF NOT EXISTS AgentInteractions (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    SessionId UUID REFERENCES AiSessions(SessionId),
    FromAgentId UUID REFERENCES AgentPrompts(Id),
    ToAgentId UUID REFERENCES AgentPrompts(Id),
    TaskRequest TEXT,
    TaskResponse TEXT,
    ExecutionTimeMs INTEGER,
    CreatedAt TIMESTAMP DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS ExecutionLogs (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    SessionId UUID REFERENCES AiSessions(SessionId),
    DatabaseId UUID REFERENCES DatabasesRegistry(Id),
    GeneratedSql TEXT,
    ExecutionStatus VARCHAR(50),
    InputTokens INTEGER,
    OutputTokens INTEGER,
    TotalCost DECIMAL(10,4),
    IsAutoHealed BOOLEAN DEFAULT false,
    ResultPreview JSONB,
    ErrorMessage TEXT,
    CreatedAt TIMESTAMP DEFAULT NOW(),
    ExecutedAt TIMESTAMP
);

CREATE TABLE IF NOT EXISTS UserAccessControl (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    UserId UUID NOT NULL,
    DatabaseId UUID REFERENCES DatabasesRegistry(Id),
    AllowedTables JSONB,
    AccessLevel VARCHAR(50) DEFAULT 'READ',
    CanViewSensitive BOOLEAN DEFAULT false,
    CreatedAt TIMESTAMP DEFAULT NOW(),
    UpdatedAt TIMESTAMP
);

CREATE TABLE IF NOT EXISTS BusinessRules (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    DatabaseId UUID REFERENCES DatabasesRegistry(Id),
    TargetTable VARCHAR(255),
    RuleDescription TEXT,
    Severity VARCHAR(20) DEFAULT 'WARNING',
    RuleCondition TEXT,
    CreatedAt TIMESTAMP DEFAULT NOW(),
    UpdatedAt TIMESTAMP
);

CREATE TABLE IF NOT EXISTS LearningRepo (
    Id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    NaturalQuery TEXT NOT NULL,
    SuccessfulSql TEXT NOT NULL,
    ContextSnapshot JSONB,
    ConfidenceScore FLOAT,
    UsageCount INTEGER DEFAULT 0,
    CreatedAt TIMESTAMP DEFAULT NOW(),
    LastUsedAt TIMESTAMP
);
";

            using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(sql, conn);
            await cmd.ExecuteNonQueryAsync();
            
            _logger.LogInformation("All WISC tables created successfully");
        }

        /// <summary>
        /// Create indexes for performance
        /// </summary>
        private async Task CreateIndexesAsync(string connectionString)
        {
            var sql = @"
-- Performance indexes
CREATE INDEX IF NOT EXISTS idx_databasetables_database ON DatabaseTables(DatabaseId);
CREATE INDEX IF NOT EXISTS idx_tablecolumns_table ON TableColumns(TableId);
CREATE INDEX IF NOT EXISTS idx_tablerelationships_source ON TableRelationships(SourceTableId);
CREATE INDEX IF NOT EXISTS idx_tablerelationships_target ON TableRelationships(TargetTableId);
CREATE INDEX IF NOT EXISTS idx_semantic_target ON SemanticSearchIndex(TargetType, TargetId);
CREATE INDEX IF NOT EXISTS idx_semantic_embedding ON SemanticSearchIndex USING ivfflat (Embedding vector_cosine_ops);
CREATE INDEX IF NOT EXISTS idx_aisessions_user ON AiSessions(UserId, TenantId);
CREATE INDEX IF NOT EXISTS idx_aisessions_status ON AiSessions(Status);
CREATE INDEX IF NOT EXISTS idx_agentinteractions_session ON AgentInteractions(SessionId);
CREATE INDEX IF NOT EXISTS idx_executionlogs_session ON ExecutionLogs(SessionId);
CREATE INDEX IF NOT EXISTS idx_executionlogs_database ON ExecutionLogs(DatabaseId);
CREATE INDEX IF NOT EXISTS idx_useraccess_user ON UserAccessControl(UserId);
";

            using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(sql, conn);
            await cmd.ExecuteNonQueryAsync();
            
            _logger.LogInformation("All indexes created successfully");
        }

        /// <summary>
        /// Execute seed SQL files
        /// </summary>
        private async Task SeedDataAsync(string connectionString, string sqlScriptsDirectory)
        {
            var seedFiles = new[]
            {
                "AgentPromptsSeed.sql",
                "SemanticSearchSeed.sql",
                "TableRelationshipsSeed.sql"
            };

            using var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync();

            foreach (var file in seedFiles)
            {
                var filePath = Path.Combine(sqlScriptsDirectory, file);
                
                if (!File.Exists(filePath))
                {
                    _logger.LogWarning("Seed file not found: {Path}", filePath);
                    continue;
                }

                var sql = await File.ReadAllTextAsync(filePath);
                
                try
                {
                    await using var cmd = new NpgsqlCommand(sql, conn);
                    await cmd.ExecuteNonQueryAsync();
                    _logger.LogInformation("Executed seed file: {File}", file);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to execute seed file: {File}", file);
                    throw;
                }
            }
        }
    }

    public class DeploymentResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = "";
        public long ExecutionTimeMs { get; set; }
        public List<string> Steps { get; set; } = new();
        public string? Error { get; set; }
    }
}
