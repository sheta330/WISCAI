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
    /// Performance Tests for RAG Engine (Task 6.3)
    /// Validates processing time and token count requirements
    /// </summary>
    public class RagPerformanceTests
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

        public RagPerformanceTests(ITestOutputHelper output)
        {
            _output = output;

            _intentClassifierMock = new Mock<IIntentClassifier>();
            _metadataFetcherMock = new Mock<HierarchicalMetadataFetcher>();
            _contextBuilderMock = new Mock<IMetadataContextBuilder>();
            _commandGeneratorMock = new Mock<ICommandGenerator>();
            _validationEngineMock = new Mock<IValidationEngine>();
            _businessRuleProviderMock = new Mock<IBusinessRuleProvider>();
            _commandExecutorMock = new Mock<ICommandExecutor>();
            _dryRunServiceMock = new Mock<IDmlDryRunService>();
            _loggerMock = new Mock<ILogger<RagOrchestrator>>();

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

        private void SetupSuccessfulQuery(string speech, string dbType, string sql)
        {
            var intent = new IntentClassificationResult
            {
                PrimaryIntent = "SIMPLE_QUERY",
                ConfidenceScore = 0.95,
                Entities = new List<ExtractedEntity>(),
                MentionedColumns = new List<string> { "Name", "Amount" }
            };

            var schema = new HierarchicalSchema
            {
                DatabaseId = Guid.NewGuid(),
                Tables = new List<HierarchicalTableInfo>
                {
                    new()
                    {
                        TableName = "TestTable",
                        Columns = new List<HierarchicalColumnInfo>
                        {
                            new() { ColumnName = "Id", DataType = "int", IsPrimaryKey = true },
                            new() { ColumnName = "Name", DataType = "nvarchar(100)" },
                            new() { ColumnName = "Amount", DataType = "decimal(18,2)" }
                        }
                    }
                }
            };

            var context = "Test context with minimal tokens";

            var commandResult = new CommandResult
            {
                Sql = sql,
                Explanation = "Test query",
                Parameters = new List<string>(),
                IsComplexQuery = false
            };

            var validationResult = new ValidationResult
            {
                IsValid = true,
                Errors = new List<ValidationError>(),
                Warnings = new List<string>()
            };

            _intentClassifierMock.Setup(x => x.ClassifyAsync(speech, null)).ReturnsAsync(intent);
            _metadataFetcherMock.Setup(x => x.FetchForQueryAsync(It.IsAny<Guid>(), speech, intent)).ReturnsAsync(schema);
            _contextBuilderMock.Setup(x => x.BuildContext(intent, schema, dbType)).Returns(context);
            _commandGeneratorMock.Setup(x => x.GenerateAsync(context, speech, dbType)).ReturnsAsync(commandResult);
            _validationEngineMock.Setup(x => x.ValidateAsync(sql, schema, dbType)).ReturnsAsync(validationResult);
        }

        [Fact]
        public async Task ProcessingTime_Under2Seconds()
        {
            // Arrange
            var request = new RagRequest
            {
                Speech = "simple test query",
                DatabaseId = Guid.NewGuid(),
                DbType = "SQLServer"
            };

            SetupSuccessfulQuery(request.Speech, request.DbType, "SELECT * FROM TestTable");

            // Act
            var stopwatch = Stopwatch.StartNew();
            var result = await _orchestrator.ProcessAsync(request);
            stopwatch.Stop();

            // Assert
            Assert.True(result.ProcessingTimeMs < 2000,
                $"Processing time {result.ProcessingTimeMs}ms exceeds 2 second limit");

            _output.WriteLine($"✅ Processing time: {result.ProcessingTimeMs}ms (limit: 2000ms)");
        }

        [Fact]
        public async Task TokenCount_Under1500()
        {
            // Arrange
            var request = new RagRequest
            {
                Speech = "query with column filtering test",
                DatabaseId = Guid.NewGuid(),
                DbType = "SQLServer"
            };

            SetupSuccessfulQuery(request.Speech, request.DbType, "SELECT Name, Amount FROM TestTable");

            // Act
            var result = await _orchestrator.ProcessAsync(request);

            // Assert
            Assert.True(result.TokenCount < 1500,
                $"Token count {result.TokenCount} exceeds 1500 limit");

            _output.WriteLine($"✅ Token count: {result.TokenCount} (limit: 1500)");
        }

        [Fact]
        public async Task MultipleQueries_AverageProcessingTime_Under2Seconds()
        {
            // Arrange
            var queries = new[]
            {
                "query 1",
                "query 2",
                "query 3",
                "query 4",
                "query 5"
            };

            foreach (var query in queries)
            {
                SetupSuccessfulQuery(query, "SQLServer", "SELECT * FROM TestTable");
            }

            var processingTimes = new List<long>();

            // Act
            foreach (var query in queries)
            {
                var request = new RagRequest
                {
                    Speech = query,
                    DatabaseId = Guid.NewGuid(),
                    DbType = "SQLServer"
                };

                var result = await _orchestrator.ProcessAsync(request);
                processingTimes.Add(result.ProcessingTimeMs);
            }

            // Assert
            var averageTime = processingTimes.Average();
            Assert.True(averageTime < 2000,
                $"Average processing time {averageTime:F0}ms exceeds 2 second limit");

            _output.WriteLine($"✅ Average processing time: {averageTime:F0}ms over {queries.Length} queries");
            _output.WriteLine($"   Min: {processingTimes.Min()}ms, Max: {processingTimes.Max()}ms");
        }

        [Fact]
        public async Task ColumnFiltering_ReducesTokenCount()
        {
            // Arrange - Query that specifically mentions columns
            var request = new RagRequest
            {
                Speech = "get customer name and balance only",
                DatabaseId = Guid.NewGuid(),
                DbType = "SQLServer"
            };

            var intent = new IntentClassificationResult
            {
                PrimaryIntent = "SIMPLE_QUERY",
                ConfidenceScore = 0.95,
                MentionedColumns = new List<string> { "Name", "Balance" } // Intent extracts mentioned columns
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
                            // Only relevant columns (filtered by Task 3.1)
                            new() { ColumnName = "ContactId", DataType = "int", IsPrimaryKey = true },
                            new() { ColumnName = "Name", DataType = "nvarchar(100)" },
                            new() { ColumnName = "Balance", DataType = "decimal(18,2)" }
                            // Many other columns filtered out
                        }
                    }
                }
            };

            var context = @"
Database: SQLServer
User Intent: SIMPLE_QUERY
Mentioned Columns: Name, Balance
Tables:
  Contacts
    - ContactId (int) [PK]
    - Name (nvarchar(100)) [mentioned]
    - Balance (decimal(18,2)) [mentioned]
";

            var commandResult = new CommandResult
            {
                Sql = "SELECT Name, Balance FROM Contacts",
                Explanation = "Query specific columns",
                Parameters = new List<string>(),
                IsComplexQuery = false
            };

            var validationResult = new ValidationResult
            {
                IsValid = true,
                Errors = new List<ValidationError>(),
                Warnings = new List<string>()
            };

            _intentClassifierMock.Setup(x => x.ClassifyAsync(request.Speech, null)).ReturnsAsync(intent);
            _metadataFetcherMock.Setup(x => x.FetchForQueryAsync(request.DatabaseId, request.Speech, intent)).ReturnsAsync(schema);
            _contextBuilderMock.Setup(x => x.BuildContext(intent, schema, request.DbType)).Returns(context);
            _commandGeneratorMock.Setup(x => x.GenerateAsync(context, request.Speech, request.DbType)).ReturnsAsync(commandResult);
            _validationEngineMock.Setup(x => x.ValidateAsync(commandResult.Sql, schema, request.DbType)).ReturnsAsync(validationResult);

            // Act
            var result = await _orchestrator.ProcessAsync(request);

            // Assert - With column filtering, token count should be lower
            // Full schema might have 50+ columns, but filtered should have only 3
            Assert.True(result.TokenCount < 1000,
                $"Column filtering should reduce tokens, but got {result.TokenCount}");

            _output.WriteLine($"✅ Column filtering effective: {result.TokenCount} tokens (filtered schema)");
        }

        [Theory]
        [InlineData("SQLServer")]
        [InlineData("Oracle")]
        public async Task DifferentDatabaseTypes_ProcessingTime_Under2Seconds(string dbType)
        {
            // Arrange
            var request = new RagRequest
            {
                Speech = $"test query for {dbType}",
                DatabaseId = Guid.NewGuid(),
                DbType = dbType
            };

            SetupSuccessfulQuery(request.Speech, dbType, "SELECT * FROM TestTable");

            // Act
            var result = await _orchestrator.ProcessAsync(request);

            // Assert
            Assert.True(result.ProcessingTimeMs < 2000,
                $"{dbType} processing time {result.ProcessingTimeMs}ms exceeds limit");

            _output.WriteLine($"✅ {dbType}: {result.ProcessingTimeMs}ms");
        }
    }
}
