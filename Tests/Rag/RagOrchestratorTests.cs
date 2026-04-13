using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using Wisc.Mind.Application.Services;
using Wisc.Mind.DynamicAgents.LLM;
using Wisc.Mind.DynamicAgents.Rag;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;
using Wisc.Mind.Services;
using Xunit;
using Xunit.Abstractions;

namespace Wisc.Mind.API.Tests.Rag
{
    /// <summary>
    /// Unit Tests for RAG Orchestrator (Task 6.1)
    /// </summary>
    public class RagOrchestratorTests
    {
        private readonly ITestOutputHelper _output;
        private readonly Mock<IIntentClassifier> _intentClassifierMock;
        private readonly Mock<HierarchicalMetadataFetcher> _metadataFetcherMock;
        private readonly Mock<IMetadataContextBuilder> _contextBuilderMock;
        private readonly Mock<ICommandGenerator> _commandGeneratorMock;
        private readonly Mock<IValidationEngine> _validationEngineMock;
        private readonly Mock<IBusinessRuleProvider> _businessRuleProviderMock;
        private readonly Mock<ICommandExecutor> _commandExecutorMock;
        private readonly Mock<IDmlDryRunService> _dryRunServiceMock;
        private readonly Mock<ILogger<RagOrchestrator>> _loggerMock;
        private readonly RagOrchestrator _orchestrator;

        public RagOrchestratorTests(ITestOutputHelper output)
        {
            _output = output;

            // Setup mocks
            _intentClassifierMock = new Mock<IIntentClassifier>();
            _metadataFetcherMock = new Mock<HierarchicalMetadataFetcher>();
            _contextBuilderMock = new Mock<IMetadataContextBuilder>();
            _commandGeneratorMock = new Mock<ICommandGenerator>();
            _validationEngineMock = new Mock<IValidationEngine>();
            _businessRuleProviderMock = new Mock<IBusinessRuleProvider>();
            _commandExecutorMock = new Mock<ICommandExecutor>();
            _dryRunServiceMock = new Mock<IDmlDryRunService>();
            _loggerMock = new Mock<ILogger<RagOrchestrator>>();

            // Create orchestrator with mocked dependencies
            _orchestrator = new RagOrchestrator(
                _intentClassifierMock.Object,
                _metadataFetcherMock.Object,
                _contextBuilderMock.Object,
                _commandGeneratorMock.Object,
                _validationEngineMock.Object,
                _businessRuleProviderMock.Object,
                _commandExecutorMock.Object,
                _dryRunServiceMock.Object,
                _loggerMock.Object
            );
        }

        [Fact]
        public async Task ProcessAsync_SimpleQuery_ReturnsSuccessResult()
        {
            // Arrange
            var request = new RagRequest
            {
                Speech = "رصيد العميل أحمد",
                DatabaseId = Guid.NewGuid(),
                DbType = "SQLServer"
            };

            var intent = new IntentClassificationResult
            {
                PrimaryIntent = "SIMPLE_QUERY",
                ConfidenceScore = 0.95,
                Entities = new List<ExtractedEntity>
                {
                    new() { Type = "CONTACT", Value = "أحمد" }
                },
                MentionedColumns = new List<string> { "Balance" }
            };

            var schema = new HierarchicalSchema
            {
                DatabaseId = request.DatabaseId,
                Tables = new List<HierarchicalTableInfo>
                {
                    new()
                    {
                        TableName = "Contacts",
                        Columns = new List<HierarchicalColumnInfo>
                        {
                            new() { ColumnName = "ContactId", DataType = "int", IsPrimaryKey = true },
                            new() { ColumnName = "ContactName", DataType = "nvarchar(100)" },
                            new() { ColumnName = "Balance", DataType = "decimal(18,2)" }
                        }
                    }
                }
            };

            var context = @"
Database Type: SQL Server
User Intent: SIMPLE_QUERY
Extracted Entities: أحمد
Relevant Tables:
  Table: Contacts
    - ContactId (int) [PK]
    - ContactName (nvarchar(100))
    - Balance (decimal(18,2))
";

            var commandResult = new CommandResult
            {
                Sql = "SELECT ContactName, Balance FROM Contacts WHERE ContactName = 'أحمد'",
                Explanation = "Query to get balance for customer أحمد",
                Parameters = new List<string>(),
                IsComplexQuery = false
            };

            var validationResult = new ValidationResult
            {
                IsValid = true,
                Errors = new List<ValidationError>(),
                Warnings = new List<string>(),
                SuggestedFix = null
            };

            _intentClassifierMock.Setup(x => x.ClassifyAsync(request.Speech, null))
                .ReturnsAsync(intent);

            _metadataFetcherMock.Setup(x => x.FetchForQueryAsync(request.DatabaseId, request.Speech, intent))
                .ReturnsAsync(schema);

            _contextBuilderMock.Setup(x => x.BuildContext(intent, schema, request.DbType))
                .Returns(context);

            _commandGeneratorMock.Setup(x => x.GenerateAsync(context, request.Speech, request.DbType))
                .ReturnsAsync(commandResult);

            _validationEngineMock.Setup(x => x.ValidateAsync(commandResult.Sql, schema, request.DbType))
                .ReturnsAsync(validationResult);

            // Act
            var result = await _orchestrator.ProcessAsync(request);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.GeneratedSql);
            Assert.Contains("SELECT", result.GeneratedSql);
            Assert.Contains("Contacts", result.GeneratedSql);
            Assert.True(result.ProcessingTimeMs > 0);
            Assert.True(result.TokenCount > 0);
            Assert.Single(result.RelevantTables);
            Assert.Equal("Contacts", result.RelevantTables[0]);

            _output.WriteLine($"✅ RAG Process completed in {result.ProcessingTimeMs}ms");
            _output.WriteLine($"   SQL: {result.GeneratedSql}");
            _output.WriteLine($"   Explanation: {result.Explanation}");
        }

        [Fact]
        public async Task ProcessAsync_InvalidQuery_ReturnsFailureResult()
        {
            // Arrange
            var request = new RagRequest
            {
                Speech = "test invalid query",
                DatabaseId = Guid.NewGuid(),
                DbType = "SQLServer"
            };

            var intent = new IntentClassificationResult
            {
                PrimaryIntent = "UNKNOWN",
                ConfidenceScore = 0.3,
                Entities = new List<ExtractedEntity>()
            };

            var schema = new HierarchicalSchema
            {
                DatabaseId = request.DatabaseId,
                Tables = new List<HierarchicalTableInfo>()
            };

            _intentClassifierMock.Setup(x => x.ClassifyAsync(request.Speech, null))
                .ReturnsAsync(intent);

            _metadataFetcherMock.Setup(x => x.FetchForQueryAsync(request.DatabaseId, request.Speech, intent))
                .ReturnsAsync(schema);

            _contextBuilderMock.Setup(x => x.BuildContext(intent, schema, request.DbType))
                .Returns("Context");

            // Act
            var result = await _orchestrator.ProcessAsync(request);

            // Assert
            Assert.False(result.Success);
            Assert.True(result.ProcessingTimeMs >= 0);

            _output.WriteLine("✅ RAG correctly handles invalid/unknown queries");
        }

        [Fact]
        public async Task ProcessAsync_ValidatesTokenCount()
        {
            // Arrange
            var request = new RagRequest
            {
                Speech = "كم سعر المنتج",
                DatabaseId = Guid.NewGuid(),
                DbType = "SQLServer"
            };

            var intent = new IntentClassificationResult
            {
                PrimaryIntent = "SIMPLE_QUERY",
                ConfidenceScore = 0.90,
                MentionedColumns = new List<string> { "Price" }
            };

            var schema = new HierarchicalSchema
            {
                DatabaseId = request.DatabaseId,
                Tables = new List<HierarchicalTableInfo>
                {
                    new()
                    {
                        TableName = "TenantProducts",
                        IsCore = true,
                        Columns = new List<HierarchicalColumnInfo>
                        {
                            new() { ColumnName = "ProductId", DataType = "int", IsPrimaryKey = true },
                            new() { ColumnName = "ProductName", DataType = "nvarchar(200)" },
                            new() { ColumnName = "Price", DataType = "decimal(18,2)" }
                        }
                    }
                }
            };

            var context = "Database: SQLServer\nUser Intent: SIMPLE_QUERY\nMentioned Columns: Price\nTables:\n  TenantProducts [CORE]\n    - ProductId (int) [PK]\n    - ProductName (nvarchar(200))\n    - Price (decimal(18,2)) [mentioned]";

            var commandResult = new CommandResult
            {
                Sql = "SELECT ProductName, Price FROM TenantProducts",
                Explanation = "Query to get product prices",
                Parameters = new List<string>(),
                IsComplexQuery = false
            };

            var validationResult = new ValidationResult
            {
                IsValid = true,
                Errors = new List<ValidationError>(),
                Warnings = new List<string>()
            };

            _intentClassifierMock.Setup(x => x.ClassifyAsync(request.Speech, null))
                .ReturnsAsync(intent);

            _metadataFetcherMock.Setup(x => x.FetchForQueryAsync(request.DatabaseId, request.Speech, intent))
                .ReturnsAsync(schema);

            _contextBuilderMock.Setup(x => x.BuildContext(intent, schema, request.DbType))
                .Returns(context);

            _commandGeneratorMock.Setup(x => x.GenerateAsync(context, request.Speech, request.DbType))
                .ReturnsAsync(commandResult);

            _validationEngineMock.Setup(x => x.ValidateAsync(commandResult.Sql, schema, request.DbType))
                .ReturnsAsync(validationResult);

            // Act
            var result = await _orchestrator.ProcessAsync(request);

            // Assert
            Assert.True(result.Success);
            Assert.True(result.TokenCount < 1500, $"Token count {result.TokenCount} exceeds limit of 1500");

            _output.WriteLine($"✅ Token count {result.TokenCount} is within limit (< 1500)");
        }

        [Fact]
        public async Task ProcessAsync_OracleDbType_GeneratesOracleSql()
        {
            // Arrange
            var request = new RagRequest
            {
                Speech = "list top 10 customers",
                DatabaseId = Guid.NewGuid(),
                DbType = "Oracle"
            };

            var intent = new IntentClassificationResult
            {
                PrimaryIntent = "SIMPLE_QUERY",
                ConfidenceScore = 0.95
            };

            var schema = new HierarchicalSchema
            {
                DatabaseId = request.DatabaseId,
                Tables = new List<HierarchicalTableInfo>
                {
                    new()
                    {
                        TableName = "Contacts",
                        Columns = new List<HierarchicalColumnInfo>
                        {
                            new() { ColumnName = "ContactId", DataType = "NUMBER", IsPrimaryKey = true },
                            new() { ColumnName = "ContactName", DataType = "VARCHAR2(100)" }
                        }
                    }
                }
            };

            var context = "Database Type: Oracle (PL/SQL)\nUser Intent: SIMPLE_QUERY\nTables:\n  Contacts\n    - ContactId (NUMBER) [PK]\n    - ContactName (VARCHAR2(100))";

            var commandResult = new CommandResult
            {
                Sql = "SELECT * FROM Contacts WHERE ROWNUM <= 10",
                Explanation = "Query top 10 customers using Oracle ROWNUM",
                Parameters = new List<string>(),
                IsComplexQuery = false
            };

            var validationResult = new ValidationResult
            {
                IsValid = true,
                Errors = new List<ValidationError>(),
                Warnings = new List<string>()
            };

            _intentClassifierMock.Setup(x => x.ClassifyAsync(request.Speech, null))
                .ReturnsAsync(intent);

            _metadataFetcherMock.Setup(x => x.FetchForQueryAsync(request.DatabaseId, request.Speech, intent))
                .ReturnsAsync(schema);

            _contextBuilderMock.Setup(x => x.BuildContext(intent, schema, request.DbType))
                .Returns(context);

            _commandGeneratorMock.Setup(x => x.GenerateAsync(context, request.Speech, request.DbType))
                .ReturnsAsync(commandResult);

            _validationEngineMock.Setup(x => x.ValidateAsync(commandResult.Sql, schema, request.DbType))
                .ReturnsAsync(validationResult);

            // Act
            var result = await _orchestrator.ProcessAsync(request);

            // Assert
            Assert.True(result.Success);
            Assert.Contains("ROWNUM", result.GeneratedSql);

            _output.WriteLine("✅ Oracle-specific SQL generated correctly");
        }
    }
}
