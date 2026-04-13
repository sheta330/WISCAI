using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wisc.Mind.API.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AgentPrompts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    AgentName = table.Column<string>(type: "text", nullable: false),
                    AgentDisplayName = table.Column<string>(type: "text", nullable: false),
                    Specialization = table.Column<string>(type: "text", nullable: false),
                    SystemPrompt = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    ModelConfig = table.Column<string>(type: "text", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    ExecutionOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgentPrompts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AiSessions",
                columns: table => new
                {
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalSpeech = table.Column<string>(type: "text", nullable: false),
                    SharedContext = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiSessions", x => x.SessionId);
                });

            migrationBuilder.CreateTable(
                name: "DatabasesRegistry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    DbName = table.Column<string>(type: "text", nullable: false),
                    DbType = table.Column<string>(type: "text", nullable: false),
                    ConnectionString = table.Column<string>(type: "text", nullable: false),
                    DbDescription = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DatabasesRegistry", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LearningRepos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    NaturalQuery = table.Column<string>(type: "text", nullable: false),
                    SuccessfulSql = table.Column<string>(type: "text", nullable: false),
                    ContextSnapshot = table.Column<string>(type: "text", nullable: true),
                    ConfidenceScore = table.Column<float>(type: "real", nullable: false),
                    UsageCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastUsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LearningRepos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "QueryAuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    DatabaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UserName = table.Column<string>(type: "text", nullable: true),
                    ClientIp = table.Column<string>(type: "text", nullable: true),
                    UserRequest = table.Column<string>(type: "text", nullable: false),
                    GeneratedSql = table.Column<string>(type: "text", nullable: true),
                    DetectedIntent = table.Column<string>(type: "text", nullable: true),
                    Success = table.Column<bool>(type: "boolean", nullable: false),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    ProcessingTimeMs = table.Column<long>(type: "bigint", nullable: false),
                    TokenCount = table.Column<int>(type: "integer", nullable: false),
                    WasRetried = table.Column<bool>(type: "boolean", nullable: false),
                    RetryCount = table.Column<int>(type: "integer", nullable: false),
                    ExecutedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QueryAuditLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SemanticSearchIndices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    TargetType = table.Column<int>(type: "integer", nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Keywords = table.Column<string>(type: "text", nullable: false),
                    Synonyms = table.Column<string>(type: "text", nullable: true),
                    Embedding = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SemanticSearchIndices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AgentInteractions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromAgentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToAgentId = table.Column<Guid>(type: "uuid", nullable: false),
                    TaskRequest = table.Column<string>(type: "text", nullable: false),
                    TaskResponse = table.Column<string>(type: "text", nullable: true),
                    ExecutionTimeMs = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgentInteractions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AgentInteractions_AgentPrompts_FromAgentId",
                        column: x => x.FromAgentId,
                        principalTable: "AgentPrompts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AgentInteractions_AgentPrompts_ToAgentId",
                        column: x => x.ToAgentId,
                        principalTable: "AgentPrompts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AgentInteractions_AiSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "AiSessions",
                        principalColumn: "SessionId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BusinessRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    DatabaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetTable = table.Column<string>(type: "text", nullable: false),
                    RuleDescription = table.Column<string>(type: "text", nullable: false),
                    Severity = table.Column<int>(type: "integer", nullable: false),
                    RuleCondition = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BusinessRules_DatabasesRegistry_DatabaseId",
                        column: x => x.DatabaseId,
                        principalTable: "DatabasesRegistry",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DatabaseTables",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    DatabaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    TableName = table.Column<string>(type: "text", nullable: false),
                    TableDescription = table.Column<string>(type: "text", nullable: true),
                    IsCore = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DatabaseTables", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DatabaseTables_DatabasesRegistry_DatabaseId",
                        column: x => x.DatabaseId,
                        principalTable: "DatabasesRegistry",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ExecutionLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DatabaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    GeneratedSql = table.Column<string>(type: "text", nullable: false),
                    ExecutionStatus = table.Column<int>(type: "integer", nullable: false),
                    InputTokens = table.Column<int>(type: "integer", nullable: false),
                    OutputTokens = table.Column<int>(type: "integer", nullable: false),
                    TotalCost = table.Column<decimal>(type: "numeric", nullable: false),
                    IsAutoHealed = table.Column<bool>(type: "boolean", nullable: false),
                    ResultPreview = table.Column<string>(type: "text", nullable: true),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExecutedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecutionLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExecutionLogs_AiSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "AiSessions",
                        principalColumn: "SessionId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExecutionLogs_DatabasesRegistry_DatabaseId",
                        column: x => x.DatabaseId,
                        principalTable: "DatabasesRegistry",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IntentBusinessRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    IntentName = table.Column<string>(type: "text", nullable: false),
                    DatabaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    TableContext = table.Column<string>(type: "text", nullable: true),
                    ColumnContext = table.Column<string>(type: "text", nullable: true),
                    RuleDescription = table.Column<string>(type: "text", nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    DomainCategory = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntentBusinessRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IntentBusinessRules_DatabasesRegistry_DatabaseId",
                        column: x => x.DatabaseId,
                        principalTable: "DatabasesRegistry",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "UserAccessControls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DatabaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    AllowedTables = table.Column<string>(type: "text", nullable: true),
                    AccessLevel = table.Column<string>(type: "text", nullable: false),
                    CanViewSensitive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserAccessControls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserAccessControls_DatabasesRegistry_DatabaseId",
                        column: x => x.DatabaseId,
                        principalTable: "DatabasesRegistry",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TableColumns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    TableId = table.Column<Guid>(type: "uuid", nullable: false),
                    ColumnName = table.Column<string>(type: "text", nullable: false),
                    DataType = table.Column<string>(type: "text", nullable: false),
                    ColumnDescription = table.Column<string>(type: "text", nullable: true),
                    IsPrimaryKey = table.Column<bool>(type: "boolean", nullable: false),
                    IsForeignKey = table.Column<bool>(type: "boolean", nullable: false),
                    IsSensitive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TableColumns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TableColumns_DatabaseTables_TableId",
                        column: x => x.TableId,
                        principalTable: "DatabaseTables",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TableRelationships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    SourceTableId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetTableId = table.Column<Guid>(type: "uuid", nullable: false),
                    JoinCondition = table.Column<string>(type: "text", nullable: false),
                    IsOptimizedPath = table.Column<bool>(type: "boolean", nullable: false),
                    UsageCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TableRelationships", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TableRelationships_DatabaseTables_SourceTableId",
                        column: x => x.SourceTableId,
                        principalTable: "DatabaseTables",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TableRelationships_DatabaseTables_TargetTableId",
                        column: x => x.TargetTableId,
                        principalTable: "DatabaseTables",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AgentInteractions_FromAgentId",
                table: "AgentInteractions",
                column: "FromAgentId");

            migrationBuilder.CreateIndex(
                name: "IX_AgentInteractions_SessionId",
                table: "AgentInteractions",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_AgentInteractions_ToAgentId",
                table: "AgentInteractions",
                column: "ToAgentId");

            migrationBuilder.CreateIndex(
                name: "IX_AgentPrompts_AgentName",
                table: "AgentPrompts",
                column: "AgentName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BusinessRules_DatabaseId",
                table: "BusinessRules",
                column: "DatabaseId");

            migrationBuilder.CreateIndex(
                name: "IX_DatabaseTables_DatabaseId_TableName",
                table: "DatabaseTables",
                columns: new[] { "DatabaseId", "TableName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExecutionLogs_DatabaseId",
                table: "ExecutionLogs",
                column: "DatabaseId");

            migrationBuilder.CreateIndex(
                name: "IX_ExecutionLogs_SessionId",
                table: "ExecutionLogs",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_IntentBusinessRules_DatabaseId",
                table: "IntentBusinessRules",
                column: "DatabaseId");

            migrationBuilder.CreateIndex(
                name: "IX_IntentBusinessRules_Intent_Database_Active",
                table: "IntentBusinessRules",
                columns: new[] { "IntentName", "DatabaseId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_QueryAuditLogs_DatabaseId_ExecutedAt",
                table: "QueryAuditLogs",
                columns: new[] { "DatabaseId", "ExecutedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_QueryAuditLogs_Success",
                table: "QueryAuditLogs",
                column: "Success");

            migrationBuilder.CreateIndex(
                name: "IX_QueryAuditLogs_UserId_ExecutedAt",
                table: "QueryAuditLogs",
                columns: new[] { "UserId", "ExecutedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SemanticSearchIndices_TargetType_TargetId",
                table: "SemanticSearchIndices",
                columns: new[] { "TargetType", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TableColumns_TableId_ColumnName",
                table: "TableColumns",
                columns: new[] { "TableId", "ColumnName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TableRelationships_SourceTableId",
                table: "TableRelationships",
                column: "SourceTableId");

            migrationBuilder.CreateIndex(
                name: "IX_TableRelationships_TargetTableId",
                table: "TableRelationships",
                column: "TargetTableId");

            migrationBuilder.CreateIndex(
                name: "IX_UserAccessControls_DatabaseId",
                table: "UserAccessControls",
                column: "DatabaseId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AgentInteractions");

            migrationBuilder.DropTable(
                name: "BusinessRules");

            migrationBuilder.DropTable(
                name: "ExecutionLogs");

            migrationBuilder.DropTable(
                name: "IntentBusinessRules");

            migrationBuilder.DropTable(
                name: "LearningRepos");

            migrationBuilder.DropTable(
                name: "QueryAuditLogs");

            migrationBuilder.DropTable(
                name: "SemanticSearchIndices");

            migrationBuilder.DropTable(
                name: "TableColumns");

            migrationBuilder.DropTable(
                name: "TableRelationships");

            migrationBuilder.DropTable(
                name: "UserAccessControls");

            migrationBuilder.DropTable(
                name: "AgentPrompts");

            migrationBuilder.DropTable(
                name: "AiSessions");

            migrationBuilder.DropTable(
                name: "DatabaseTables");

            migrationBuilder.DropTable(
                name: "DatabasesRegistry");
        }
    }
}
