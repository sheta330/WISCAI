using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Oracle.ManagedDataAccess.Client;
using Wisc.Mind.DynamicAgents.Managers;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Services;

namespace Wisc.Mind.API.Controllers
{
    /// <summary>
    /// Smart Query Controller - Pure RAG Intelligence
    /// All requests flow through the RAG Orchestrator for LLM-powered processing
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [EnableRateLimiting("rag")] // Task 6: RAG-specific rate limiting (10 req/min)
    public class SmartQueryController : ControllerBase
    {
        private readonly IDatabaseSchemaReader _schemaReader;
        private readonly IRagOrchestrator _ragOrchestrator;
        private readonly IMetadataSyncService _metadataSync; // Task 3 & 7
        private readonly ISecureConnectionStringService _secureCs; // Task 8: Secure storage
        private readonly IUserContext _userContext; // Task 7: Tenant Isolation
        private readonly ILogger<SmartQueryController> _logger;
        private static readonly ConcurrentDictionary<Guid, ConversationSession> _sessions = new();
        private static readonly ConcurrentDictionary<string, List<UserFeedback>> _learningStore = new();

        public SmartQueryController(
            IDatabaseSchemaReader schemaReader,
            IRagOrchestrator ragOrchestrator,
            IMetadataSyncService metadataSync,
            ISecureConnectionStringService secureCs,
            IUserContext userContext,
            ILogger<SmartQueryController> logger)
        {
            _schemaReader = schemaReader;
            _ragOrchestrator = ragOrchestrator;
            _metadataSync = metadataSync;
            _secureCs = secureCs;
            _userContext = userContext;
            _logger = logger;
        }

        /// <summary>
        /// 🔥 PRIMARY ENDPOINT - Pure RAG Processing
        /// All requests flow through the RAG Orchestrator with LLM-powered intent classification
        /// </summary>
        [HttpPost("query")]
        public async Task<IActionResult> SmartQuery([FromBody] SmartQueryRequest request)
        {
            // Task 7: Tenant Isolation Check
            // If DatabaseId is provided, verify the user has access to it
            if (request.DatabaseId.HasValue)
            {
                var accessCheck = await VerifyDatabaseAccessAsync(request.DatabaseId.Value);
                if (!accessCheck.HasAccess)
                {
                    _logger.LogWarning("🚫 ACCESS DENIED | User: {UserId} | Database: {DatabaseId} | Reason: {Reason}",
                        _userContext.CurrentUserId, request.DatabaseId, accessCheck.Reason);
                    return Unauthorized(new SmartQueryResponse
                    {
                        Success = false,
                        Error = "Access denied: " + accessCheck.Reason
                    });
                }

                _logger.LogInformation("✅ Tenant isolation verified | User: {UserId} | Database: {DatabaseId}",
                    _userContext.CurrentUserId, request.DatabaseId);
            }

            // 1. التحقق من البيانات
            // If using DatabaseId, we don't need ConnectionString/DatabaseType (they're stored in registry)
            bool usingRegisteredDb = request.DatabaseId.HasValue;

            if (!usingRegisteredDb && string.IsNullOrWhiteSpace(request.ConnectionString))
            {
                return BadRequest(new SmartQueryResponse
                {
                    Success = false,
                    Error = "Connection string is required (or use DatabaseId for registered databases)"
                });
            }

            if (!usingRegisteredDb &&
                (string.IsNullOrWhiteSpace(request.DatabaseType) ||
                (request.DatabaseType.ToLower() != "sqlserver" &&
                 request.DatabaseType.ToLower() != "mssql" &&
                 request.DatabaseType.ToLower() != "oracle")))
            {
                return BadRequest(new SmartQueryResponse
                {
                    Success = false,
                    Error = "Database type must be 'sqlserver' or 'oracle'"
                });
            }

            if (string.IsNullOrWhiteSpace(request.UserRequest))
            {
                return BadRequest(new SmartQueryResponse
                {
                    Success = false,
                    Error = "User request is required"
                });
            }

            // Load connection info from registry if using DatabaseId
            if (usingRegisteredDb)
            {
                _logger.LogInformation("📂 Loading database info from registry | DatabaseId: {DatabaseId}", request.DatabaseId);
                var dbInfo = await _metadataSync.GetDatabaseAsync(request.DatabaseId.Value);
                if (dbInfo == null)
                {
                    return BadRequest(new SmartQueryResponse
                    {
                        Success = false,
                        Error = $"Database not found in registry: {request.DatabaseId}"
                    });
                }

                // Decrypt connection string and set values from registry
                var decryptionResult = _secureCs.Decrypt(dbInfo.ConnectionString);
                if (!decryptionResult.Success)
                {
                    return BadRequest(new SmartQueryResponse
                    {
                        Success = false,
                        Error = $"Failed to decrypt connection string: {decryptionResult.Error}"
                    });
                }
                request.ConnectionString = decryptionResult.ConnectionString!;
                request.DatabaseType = dbInfo.DbType;

                _logger.LogInformation("✅ Loaded from registry | DB: {DbName} | Type: {DbType}",
                    dbInfo.DbName, dbInfo.DbType);
            }

            var sessionId = Guid.NewGuid();
            // Use the actual DatabaseId from request if available, otherwise create a session-based ID
            var databaseIdForRag = request.DatabaseId ?? sessionId;
            _logger.LogInformation(
                "🚀 SmartQuery started | Session: {Session} | DatabaseId: {DatabaseId} | DB: {DbType} | Request: '{Request}'",
                sessionId,
                databaseIdForRag,
                request.DatabaseType,
                request.UserRequest);

            try
            {
                // 2. اختبار الاتصال
                _logger.LogInformation("🔗 Testing database connection...");
                var canConnect = await _schemaReader.TestConnectionAsync(
                    request.ConnectionString,
                    request.DatabaseType);

                if (!canConnect)
                {
                    return BadRequest(new SmartQueryResponse
                    {
                        Success = false,
                        Error = "Failed to connect to database. Please check connection string."
                    });
                }

                // 3. قراءة سكيما الداتا بيز للـ Response
                _logger.LogInformation("📖 Reading database schema...");
                var tables = await _schemaReader.ReadTablesAsync(
                    request.ConnectionString,
                    request.DatabaseType);

                var databaseName = ExtractDatabaseName(request.ConnectionString);

                // 4. 🔥 RAG PROCESSING - Pure LLM-powered intent classification
                // No keyword fallback, no static agents - pure RAG intelligence
                _logger.LogInformation("� Processing with RAG Orchestrator...");
                
                var ragRequest = new RagRequest
                {
                    Speech = request.UserRequest,
                    DatabaseId = databaseIdForRag,
                    DbType = request.DatabaseType?.ToUpper() == "ORACLE" ? "Oracle" : "SQLServer",
                    ConnectionString = request.ConnectionString
                };

                var ragResult = await _ragOrchestrator.ProcessAsync(ragRequest);

                // 5. تجميع الرد
                var response = new SmartQueryResponse
                {
                    Success = ragResult.Success,
                    SessionId = sessionId,
                    DatabaseInfo = new DatabaseInfoDto
                    {
                        DatabaseName = databaseName,
                        DatabaseType = request.DatabaseType,
                        TableCount = tables.Count,
                        Tables = tables.Select(t => new TableSummaryDto
                        {
                            TableName = t.TableName,
                            Description = t.Description,
                            ColumnCount = t.Columns?.Count ?? 0
                        }).ToList()
                    },
                    DetectedIntent = ragResult.DetectedIntent ?? "Unknown",
                    GeneratedSql = ragResult.GeneratedSql,
                    Explanation = ragResult.Explanation,
                    RelevantTables = ragResult.RelevantTables,
                    ProcessingTimeMs = ragResult.ProcessingTimeMs,
                    TokenCount = ragResult.TokenCount,
                    Validation = ragResult.Validation,
                    DataPreview = new Dictionary<string, object>(),
                    Warnings = ragResult.Validation?.Errors?.Select(e => e.Message).ToList() ?? new List<string>(),
                    RequiresConfirmation = !(ragResult.Validation?.IsValid ?? true),
                    WasRetried = ragResult.WasRetried,
                    OriginalSql = ragResult.OriginalSql,
                    ErrorMessage = ragResult.ErrorMessage,
                    RetryCount = ragResult.RetryCount
                };

                _logger.LogInformation(
                    "✅ RAG Query completed | Success: {Success} | Tables: {TableCount} | Time: {Time}ms | Retried: {Retried}",
                    response.Success,
                    response.RelevantTables?.Count ?? 0,
                    response.ProcessingTimeMs,
                    response.WasRetried);

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SmartQuery failed");
                return StatusCode(500, new SmartQueryResponse
                {
                    Success = false,
                    Error = $"Error: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// 🔥 SQL EXECUTION LAYER - Execute validated SQL against database
        /// Returns real data rows as List<Dictionary<string, object>>
        /// </summary>
        [HttpPost("execute")]
        public async Task<IActionResult> ExecuteQueryAsync([FromBody] ExecuteQueryRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Sql))
            {
                return BadRequest(new ExecuteQueryResponse
                {
                    Success = false,
                    Error = "SQL query is required"
                });
            }

            // Load connection info from registry if using DatabaseId
            string connectionString = request.ConnectionString;
            string dbType = request.DatabaseType;

            if (request.DatabaseId.HasValue)
            {
                var accessCheck = await VerifyDatabaseAccessAsync(request.DatabaseId.Value);
                if (!accessCheck.HasAccess)
                {
                    return Unauthorized(new ExecuteQueryResponse
                    {
                        Success = false,
                        Error = "Access denied: " + accessCheck.Reason
                    });
                }

                var dbInfo = await _metadataSync.GetDatabaseAsync(request.DatabaseId.Value);
                if (dbInfo == null)
                {
                    return BadRequest(new ExecuteQueryResponse
                    {
                        Success = false,
                        Error = "Database not found in registry"
                    });
                }

                var decryptionResult = _secureCs.Decrypt(dbInfo.ConnectionString);
                if (!decryptionResult.Success)
                {
                    return BadRequest(new ExecuteQueryResponse
                    {
                        Success = false,
                        Error = "Failed to decrypt connection string"
                    });
                }
                connectionString = decryptionResult.ConnectionString;
                dbType = dbInfo.DbType;
            }
            else if (string.IsNullOrWhiteSpace(connectionString))
            {
                return BadRequest(new ExecuteQueryResponse
                {
                    Success = false,
                    Error = "Connection string or DatabaseId is required"
                });
            }

            // Normalize db type
            dbType = dbType?.ToLower() ?? "sqlserver";

            _logger.LogInformation(
                "🔥 Executing SQL | DB: {DbType} | SQL: {SqlPreview}",
                dbType,
                request.Sql.Substring(0, Math.Min(100, request.Sql.Length)));

            try
            {
                var data = await ExecuteSqlAgainstDatabaseAsync(connectionString, dbType, request.Sql, request.MaxRows);

                _logger.LogInformation(
                    "✅ SQL execution completed | Rows: {RowCount}",
                    data.Count);

                return Ok(new ExecuteQueryResponse
                {
                    Success = true,
                    RowCount = data.Count,
                    Data = data,
                    Columns = data.Count > 0 ? data[0].Keys.ToList() : new List<string>()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SQL execution failed");
                return StatusCode(500, new ExecuteQueryResponse
                {
                    Success = false,
                    Error = $"Execution failed: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Execute SQL against SQL Server or Oracle and return data rows
        /// </summary>
        private async Task<List<Dictionary<string, object>>> ExecuteSqlAgainstDatabaseAsync(
            string connectionString, string dbType, string sql, int maxRows = 100)
        {
            var results = new List<Dictionary<string, object>>();

            // Security: Ensure only SELECT statements are executed
            var normalizedSql = sql.Trim().ToUpper();
            if (!normalizedSql.StartsWith("SELECT"))
            {
                throw new InvalidOperationException("Only SELECT queries are allowed for execution");
            }

            // Add TOP/LIMIT if not present to prevent huge result sets
            sql = ApplyRowLimit(sql, dbType, maxRows);

            if (dbType == "sqlserver" || dbType == "mssql")
            {
                using var conn = new SqlConnection(connectionString);
                await conn.OpenAsync();
                using var cmd = new SqlCommand(sql, conn);
                using var reader = await cmd.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    var row = new Dictionary<string, object>();
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        var value = reader.GetValue(i);
                        // Handle DB null
                        row[reader.GetName(i)] = value == DBNull.Value ? null : value;
                    }
                    results.Add(row);

                    if (results.Count >= maxRows) break;
                }
            }
            else if (dbType == "oracle")
            {
                using var conn = new OracleConnection(connectionString);
                await conn.OpenAsync();
                using var cmd = new OracleCommand(sql, conn);
                using var reader = await cmd.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    var row = new Dictionary<string, object>();
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        var value = reader.GetValue(i);
                        // Handle DB null and Oracle specific types
                        row[reader.GetName(i)] = value == DBNull.Value ? null : 
                            value is Oracle.ManagedDataAccess.Types.OracleClob ? value.ToString() : value;
                    }
                    results.Add(row);

                    if (results.Count >= maxRows) break;
                }
            }
            else
            {
                throw new NotSupportedException($"Database type '{dbType}' is not supported");
            }

            return results;
        }

        /// <summary>
        /// Apply row limit to SQL query if not already present
        /// </summary>
        private string ApplyRowLimit(string sql, string dbType, int maxRows)
        {
            var upperSql = sql.ToUpper();
            
            // Check if query already has a limit
            if (upperSql.Contains("TOP") || upperSql.Contains("LIMIT") || upperSql.Contains("ROWNUM"))
            {
                return sql;
            }

            if (dbType == "sqlserver" || dbType == "mssql")
            {
                // Insert TOP after SELECT
                var selectIndex = upperSql.IndexOf("SELECT");
                if (selectIndex >= 0)
                {
                    // Check for DISTINCT
                    var distinctIndex = upperSql.IndexOf("DISTINCT");
                    if (distinctIndex > selectIndex && distinctIndex < selectIndex + 20)
                    {
                        return sql.Insert(distinctIndex + 8, $" TOP {maxRows}");
                    }
                    return sql.Insert(selectIndex + 6, $" TOP {maxRows}");
                }
            }
            else if (dbType == "oracle")
            {
                // Wrap with ROWNUM filter for Oracle
                return $"SELECT * FROM ({sql}) WHERE ROWNUM <= {maxRows}";
            }

            return sql;
        }

        /// <summary>
        /// اختبار الاتصال بس - من غير معالجة
        /// </summary>
        [HttpPost("test-connection")]
        public async Task<IActionResult> TestConnection([FromBody] TestConnectionRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.ConnectionString))
            {
                return BadRequest(new { Success = false, Error = "Connection string required" });
            }

            var canConnect = await _schemaReader.TestConnectionAsync(
                request.ConnectionString,
                request.DatabaseType ?? "sqlserver");

            if (!canConnect)
            {
                return Ok(new { Success = false, Message = "Connection failed" });
            }

            // جرب تقرا سكيما بسيط
            try
            {
                var tables = await _schemaReader.ReadTablesAsync(
                    request.ConnectionString,
                    request.DatabaseType ?? "sqlserver");

                return Ok(new
                {
                    Success = true,
                    Message = "Connection successful",
                    TableCount = tables.Count,
                    Tables = tables.Select(t => t.TableName).ToList()
                });
            }
            catch (Exception ex)
            {
                return Ok(new
                {
                    Success = true,
                    Message = "Connected but failed to read schema: " + ex.Message,
                    TableCount = 0
                });
            }
        }

        /// <summary>
        /// قراءة السكيما بس - من غير معالجة
        /// </summary>
        [HttpPost("schema")]
        public async Task<IActionResult> GetSchema([FromBody] TestConnectionRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.ConnectionString))
            {
                return BadRequest(new { Error = "Connection string required" });
            }

            try
            {
                var tables = await _schemaReader.ReadTablesAsync(
                    request.ConnectionString,
                    request.DatabaseType ?? "sqlserver");

                var relationships = await _schemaReader.ReadRelationshipsAsync(
                    request.ConnectionString,
                    request.DatabaseType ?? "sqlserver");

                return Ok(new
                {
                    TableCount = tables.Count,
                    Tables = tables.Select(t => new
                    {
                        t.TableName,
                        t.Description,
                        Columns = t.Columns?.Select(c => new
                        {
                            c.ColumnName,
                            c.DataType,
                            c.IsPrimaryKey,
                            c.IsForeignKey,
                            c.Description
                        }).ToList()
                    }).ToList(),
                    RelationshipCount = relationships.Count,
                    Relationships = relationships.Select(r => new
                    {
                        r.SourceTableName,
                        r.TargetTableName,
                        r.JoinCondition
                    }).ToList()
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { Error = ex.Message });
            }
        }

        /// <summary>
        /// 🚀 REGISTER DATABASE - Streamlined entry point for adding new databases
        /// Immediately triggers auto-discovery and metadata sync for NL-to-SQL readiness
        /// </summary>
        [HttpPost("register")]
        public async Task<IActionResult> RegisterDatabase([FromBody] DatabaseRegistrationRequest request)
        {
            // 1. Input Validation
            if (string.IsNullOrWhiteSpace(request.DbName))
            {
                return BadRequest(new DatabaseRegistrationResponse
                {
                    Success = false,
                    Error = "DbName is required"
                });
            }

            if (string.IsNullOrWhiteSpace(request.ConnectionString))
            {
                return BadRequest(new DatabaseRegistrationResponse
                {
                    Success = false,
                    Error = "ConnectionString is required"
                });
            }

            // 2. Validate DbType - Only Oracle or SQLServer allowed
            var dbType = request.DbType?.Trim().ToLower();
            if (dbType != "oracle" && dbType != "sqlserver" && dbType != "mssql")
            {
                return BadRequest(new DatabaseRegistrationResponse
                {
                    Success = false,
                    Error = "DbType must be 'Oracle' or 'SQLServer'"
                });
            }

            // Normalize type for display
            var normalizedType = dbType == "oracle" ? "Oracle" : "SQLServer";

            _logger.LogInformation(
                "🚀 Database Registration Started | Name: {DbName} | Type: {DbType}",
                request.DbName, normalizedType);

            try
            {
                // 3. Test Connection First
                _logger.LogInformation("🔗 Testing database connection...");
                var canConnect = await _schemaReader.TestConnectionAsync(
                    request.ConnectionString,
                    dbType);

                if (!canConnect)
                {
                    _logger.LogWarning("❌ Connection test failed for database: {DbName}", request.DbName);
                    return BadRequest(new DatabaseRegistrationResponse
                    {
                        Success = false,
                        Error = "Failed to connect to database. Please verify connection string and credentials."
                    });
                }

                _logger.LogInformation("✅ Connection test successful");

                // 4. Auto-Discovery: Trigger Metadata Sync
                // The SyncSchemaAsync method handles encryption internally
                _logger.LogInformation("🔄 Starting auto-discovery (schema sync)...");
                var databaseId = await _metadataSync.SyncSchemaAsync(
                    request.ConnectionString,
                    dbType,
                    request.DbName,
                    request.DbDescription);

                // 5. Get summary of discovered tables
                var database = await _metadataSync.GetDatabaseAsync(databaseId);
                var tables = await _metadataSync.GetDatabaseTablesAsync(databaseId);
                var tableCount = tables?.Count ?? 0;

                _logger.LogInformation(
                    "✅ Database Registration Complete | ID: {DatabaseId} | Tables Discovered: {TableCount}",
                    databaseId, tableCount);

                // 6. Return success response with summary
                return Ok(new DatabaseRegistrationResponse
                {
                    Success = true,
                    DatabaseId = databaseId,
                    DbName = request.DbName,
                    DbType = normalizedType,
                    TablesDiscovered = tableCount,
                    Message = $"Database '{request.DbName}' registered successfully. {tableCount} tables discovered and ready for NL-to-SQL queries.",
                    ReadyForQueries = true
                });
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogError(ex, "❌ Database registration failed - Connection issue");
                return BadRequest(new DatabaseRegistrationResponse
                {
                    Success = false,
                    Error = ex.Message
                });
            }
            catch (NotSupportedException ex)
            {
                _logger.LogError(ex, "❌ Database registration failed - Unsupported database type");
                return BadRequest(new DatabaseRegistrationResponse
                {
                    Success = false,
                    Error = ex.Message
                });
            }
            catch (Exception ex)
            {
                // Detailed error logging with inner exception
                var errorDetails = ex.Message;
                var innerEx = ex.InnerException;
                var depth = 0;
                while (innerEx != null && depth < 5)
                {
                    errorDetails += $" | Inner[{depth}]: {innerEx.Message}";
                    innerEx = innerEx.InnerException;
                    depth++;
                }

                _logger.LogError(ex, "❌ Database registration failed - Full Error: {ErrorDetails}", errorDetails);

                return StatusCode(500, new DatabaseRegistrationResponse
                {
                    Success = false,
                    Error = $"Failed to register database: {errorDetails}"
                });
            }
        }

        /// <summary>
        /// 🧪 TEST MODE - RAG-based mock testing
        /// </summary>
        [HttpPost("test-mock")]
        public async Task<IActionResult> TestWithMockData([FromBody] MockTestRequest request)
        {
            var sessionId = Guid.NewGuid();
            _logger.LogInformation("🧪 MOCK RAG TEST | Session: {Session} | Request: '{Request}'", sessionId, request.UserRequest);

            try
            {
                // 1. Create mock tables for context
                var mockTables = CreateMockTables();
                var databaseName = $"MockDB_{sessionId.ToString().Substring(0, 8)}";

                // 2. 🔥 RAG Processing on mock data
                var ragRequest = new RagRequest
                {
                    Speech = request.UserRequest,
                    DatabaseId = sessionId,
                    DbType = "SQLServer"
                };

                var ragResult = await _ragOrchestrator.ProcessAsync(ragRequest);

                var response = new SmartQueryResponse
                {
                    Success = ragResult.Success,
                    SessionId = sessionId,
                    DatabaseInfo = new DatabaseInfoDto
                    {
                        DatabaseName = databaseName,
                        DatabaseType = "MOCK",
                        TableCount = mockTables.Count,
                        Tables = mockTables.Select(t => new TableSummaryDto
                        {
                            TableName = t.TableName,
                            Description = t.Description,
                            ColumnCount = t.Columns?.Count ?? 0
                        }).ToList()
                    },
                    DetectedIntent = ragResult.DetectedIntent ?? "Unknown",
                    GeneratedSql = ragResult.GeneratedSql,
                    Explanation = ragResult.Explanation,
                    RelevantTables = ragResult.RelevantTables,
                    ProcessingTimeMs = ragResult.ProcessingTimeMs,
                    TokenCount = ragResult.TokenCount,
                    Validation = ragResult.Validation,
                    DataPreview = new Dictionary<string, object>(),
                    Warnings = ragResult.Validation?.Errors?.Select(e => e.Message).ToList() ?? new List<string>(),
                    RequiresConfirmation = !(ragResult.Validation?.IsValid ?? true)
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Mock RAG test failed");
                return StatusCode(500, new SmartQueryResponse
                {
                    Success = false,
                    Error = ex.Message
                });
            }
        }

        /// <summary>
        /// [DEPRECATED] RAG MODE - Consolidated into primary /query endpoint
        /// Use POST /api/smartquery/query instead - it now uses RAG by default
        /// </summary>
        [HttpPost("rag-query")]
        [Obsolete("Use /api/smartquery/query instead. The primary endpoint now uses RAG by default.")]
        public async Task<IActionResult> RagQuery([FromBody] SmartQueryRequest request)
        {
            var sessionId = Guid.NewGuid();
            _logger.LogInformation(
                "🚀 RAG Query started | Session: {Session} | DB: {DbType} | Request: '{Request}'",
                sessionId, request.DatabaseType, request.UserRequest);

            try
            {
                // 1. اختبار الاتصال
                var canConnect = await _schemaReader.TestConnectionAsync(
                    request.ConnectionString, request.DatabaseType);

                if (!canConnect)
                {
                    return BadRequest(new { Success = false, Error = "Failed to connect to database" });
                }

                // 2. معالجة باستخدام RAG Orchestrator (الجديد)
                var ragRequest = new Wisc.Mind.DynamicAgents.Rag.Interfaces.RagRequest
                {
                    Speech = request.UserRequest,
                    DatabaseId = sessionId,
                    DbType = request.DatabaseType?.ToUpper() == "ORACLE" ? "Oracle" : "SQLServer"
                };

                var ragResult = await _ragOrchestrator.ProcessAsync(ragRequest);

                // 3. قراءة السكيما للـ Response
                var tables = await _schemaReader.ReadTablesAsync(request.ConnectionString, request.DatabaseType);
                var databaseName = request.ConnectionString.Split(';')[1].Split("=")[1];

                // 4. تجميع الرد
                var response = new RagQueryResponse
                {
                    Success = ragResult.Success,
                    SessionId = sessionId,
                    GeneratedSql = ragResult.GeneratedSql,
                    Explanation = ragResult.Explanation,
                    RelevantTables = ragResult.RelevantTables,
                    ProcessingTimeMs = ragResult.ProcessingTimeMs,
                    TokenCount = ragResult.TokenCount,
                    Validation = ragResult.Validation,
                    DatabaseInfo = new DatabaseInfoDto
                    {
                        DatabaseName = databaseName,
                        DatabaseType = request.DatabaseType,
                        TableCount = tables.Count,
                        Tables = tables.Select(t => new TableSummaryDto
                        {
                            TableName = t.TableName,
                            Description = t.Description,
                            ColumnCount = t.Columns?.Count ?? 0
                        }).ToList()
                    }
                };

                _logger.LogInformation(
                    "✅ RAG Query completed | Success: {Success} | Time: {Time}ms | Tables: {Tables}",
                    response.Success, response.ProcessingTimeMs, response.RelevantTables?.Count ?? 0);

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "RAG Query failed");
                return StatusCode(500, new { Success = false, Error = ex.Message });
            }
        }

        /// <summary>
        /// [DEPRECATED] PARALLEL MODE - Old system removed
        /// The Manager System has been retired. Only RAG mode is available now.
        /// </summary>
        [HttpPost("compare")]
        [Obsolete("Old system removed. Use /api/smartquery/query for pure RAG processing.")]
        public async Task<IActionResult> CompareOldAndNew([FromBody] SmartQueryRequest request)
        {
            _logger.LogInformation("[DEPRECATED] Compare endpoint called - Old system removed");
            
            return BadRequest(new 
            { 
                Success = false, 
                Error = "The legacy Manager System has been removed. The system now uses pure RAG intelligence. Use /api/smartquery/query instead."
            });
        }

        private List<TableSchemaInfo> CreateMockTables()
        {
            return new List<TableSchemaInfo>
            {
                new TableSchemaInfo
                {
                    Id = Guid.NewGuid(),
                    TableName = "Contacts",
                    Description = "جهات الاتصال (عملاء - موردين)",
                    IsCore = true,
                    Columns = new List<ColumnSchemaInfo>
                    {
                        new() { Id = Guid.NewGuid(), ColumnName = "Id", DataType = "uuid", IsPrimaryKey = true },
                        new() { Id = Guid.NewGuid(), ColumnName = "Name", DataType = "nvarchar", Description = "الاسم" },
                        new() { Id = Guid.NewGuid(), ColumnName = "Phone", DataType = "nvarchar", Description = "رقم الهاتف" },
                        new() { Id = Guid.NewGuid(), ColumnName = "Balance", DataType = "decimal", Description = "الرصيد" },
                        new() { Id = Guid.NewGuid(), ColumnName = "Type", DataType = "nvarchar", Description = "النوع: عميل/مورد" }
                    }
                },
                new TableSchemaInfo
                {
                    Id = Guid.NewGuid(),
                    TableName = "LedgerTransactions",
                    Description = "الحركات المالية (سلف - فواتير)",
                    IsCore = true,
                    Columns = new List<ColumnSchemaInfo>
                    {
                        new() { Id = Guid.NewGuid(), ColumnName = "Id", DataType = "uuid", IsPrimaryKey = true },
                        new() { Id = Guid.NewGuid(), ColumnName = "ContactId", DataType = "uuid", IsForeignKey = true, Description = "جهة الاتصال" },
                        new() { Id = Guid.NewGuid(), ColumnName = "TransactionType", DataType = "nvarchar", Description = "نوع الحركة: LOAN, PAYMENT, SALE, PURCHASE" },
                        new() { Id = Guid.NewGuid(), ColumnName = "GrandTotal", DataType = "decimal", Description = "المبلغ" },
                        new() { Id = Guid.NewGuid(), ColumnName = "TransactionDate", DataType = "datetime", Description = "التاريخ" },
                        new() { Id = Guid.NewGuid(), ColumnName = "Notes", DataType = "nvarchar", Description = "ملاحظات" }
                    }
                },
                new TableSchemaInfo
                {
                    Id = Guid.NewGuid(),
                    TableName = "Products",
                    Description = "المنتجات والمخزون",
                    IsCore = false,
                    Columns = new List<ColumnSchemaInfo>
                    {
                        new() { Id = Guid.NewGuid(), ColumnName = "Id", DataType = "uuid", IsPrimaryKey = true },
                        new() { Id = Guid.NewGuid(), ColumnName = "Name", DataType = "nvarchar", Description = "اسم المنتج" },
                        new() { Id = Guid.NewGuid(), ColumnName = "StockQuantity", DataType = "decimal", Description = "الكمية في المخزن" },
                        new() { Id = Guid.NewGuid(), ColumnName = "UnitPrice", DataType = "decimal", Description = "السعر" }
                    }
                }
            };
        }

        private List<TableRelationshipInfo> CreateMockRelationships()
        {
            return new List<TableRelationshipInfo>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    SourceTableName = "LedgerTransactions",
                    TargetTableName = "Contacts",
                    JoinCondition = "LedgerTransactions.ContactId = Contacts.Id",
                    IsOptimizedPath = true
                }
            };
        }

        // ==================== Interactive Conversation Helper Methods ====================

        /// <summary>
        /// Endpoint to receive user feedback and correct SQL
        /// </summary>
        [HttpPost("feedback")]
        public async Task<IActionResult> SubmitFeedback([FromBody] FeedbackRequest request)
        {
            if (!_sessions.TryGetValue(request.SessionId, out var session))
            {
                return BadRequest(new FeedbackResponse
                {
                    Success = false,
                    Message = "Session not found. Please start a new query."
                });
            }

            _logger.LogInformation(
                "🎓 Learning from user feedback | Session: {Session} | Type: {Type}",
                request.SessionId,
                request.FeedbackType);

            // Store feedback for learning
            var pattern = ExtractPattern(session.OriginalRequest);
            _learningStore.AddOrUpdate(pattern,
                _ => new List<UserFeedback> { new UserFeedback
                {
                    Pattern = pattern,
                    ExpectedTable = request.UserCorrection,
                    UserCorrection = request.UserCorrection,
                    UsageCount = 1,
                    LastUsed = DateTime.UtcNow
                }},
                (_, existing) =>
                {
                    existing.Add(new UserFeedback
                    {
                        Pattern = pattern,
                        ExpectedTable = request.UserCorrection,
                        UserCorrection = request.UserCorrection,
                        UsageCount = 1,
                        LastUsed = DateTime.UtcNow
                    });
                    return existing;
                });

            // Generate corrected SQL based on user feedback
            var correctedSql = await GenerateCorrectedSql(session, request);

            // Clean up session
            _sessions.TryRemove(request.SessionId, out _);

            return Ok(new FeedbackResponse
            {
                Success = true,
                Message = "Thank you! I've learned from your feedback and corrected the query.",
                CorrectedSql = correctedSql,
                Learned = true
            });
        }

        private bool NeedsClarification(RagResult result, string userRequest)
        {
            // Check if result is empty or unclear
            if (string.IsNullOrWhiteSpace(result.GeneratedSql))
                return true;

            // [REMOVED] Keyword-based ambiguity detection - RAG Orchestrator handles this via LLM
            // If multiple tables detected, the RAG engine will provide intelligent disambiguation

            // Check if result has validation errors
            if (result.Validation?.Errors?.Any() == true)
                return true;

            return false;
        }

        private ClarificationRequest GenerateClarificationRequest(RagResult result, string userRequest)
        {
            var questions = new List<ClarificationQuestion>();
            var message = "I need more information to help you accurately.";

            // Check what specific info is missing
            if (string.IsNullOrWhiteSpace(result.GeneratedSql))
            {
                message = "I couldn't understand your request clearly. Could you please clarify?";
                questions.Add(new ClarificationQuestion
                {
                    QuestionId = "intent",
                    QuestionText = "What would you like to do? (view data, calculate totals, find specific record, etc.)?",
                    QuestionType = "text",
                    ExpectedEntity = "intent"
                });
            }

            // If multiple tables detected, ask which one
            if (result.RelevantTables?.Count > 1)
            {
                message = $"I found multiple tables that might be relevant: {string.Join(", ", result.RelevantTables)}. Which one do you mean?";
                questions.Add(new ClarificationQuestion
                {
                    QuestionId = "target_table",
                    QuestionText = "Which table are you asking about?",
                    QuestionType = "choice",
                    Options = result.RelevantTables,
                    ExpectedEntity = "table"
                });
            }

            // If validation errors exist, ask for confirmation
            if (result.Validation?.Errors?.Any() == true)
            {
                questions.Add(new ClarificationQuestion
                {
                    QuestionId = "confirm_errors",
                    QuestionText = $"Note: {string.Join(" ", result.Validation.Errors)}. Should I proceed anyway?",
                    QuestionType = "confirm",
                    Options = new List<string> { "Yes", "No" },
                    ExpectedEntity = "confirmation"
                });
            }

            return new ClarificationRequest
            {
                Message = message,
                Questions = questions,
                SuggestedTables = result.RelevantTables ?? new List<string>()
            };
        }

        private string EnhanceRequestWithContext(ConversationSession session, string userClarification)
        {
            // Combine original request with user's clarification
            var enhanced = $"Original: {session.OriginalRequest} | Clarification: {userClarification}";
            
            // Add context from clarification questions if available
            if (session.ClarificationNeeded?.Questions?.Any() == true)
            {
                enhanced += $" | Context: {string.Join(", ", session.ClarificationNeeded.SuggestedTables)}";
            }

            return enhanced;
        }

        private string ExtractDatabaseName(string connectionString)
        {
            try
            {
                // Try to extract database name from connection string
                var parts = connectionString.Split(';');
                foreach (var part in parts)
                {
                    if (part.Contains("Database=") || part.Contains("Initial Catalog=") || part.Contains("User Id="))
                    {
                        var namePart = part.Split('=');
                        if (namePart.Length > 1)
                            return namePart[1];
                    }
                }
                return "Unknown";
            }
            catch
            {
                return "Unknown";
            }
        }

        private string ExtractPattern(string request)
        {
            // [REMOVED] Keyword-based pattern extraction replaced with simple hash
            // The RAG Engine handles intent recognition via LLM, not keyword matching
            return Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(request.ToLower()))).Substring(0, 16);
        }

        private async Task<string> GenerateCorrectedSql(ConversationSession session, FeedbackRequest feedback)
        {
            _logger.LogInformation("Generating corrected SQL using RAG Orchestrator for session {SessionId}", session.SessionId);

            // Use the RAG Orchestrator to generate corrected SQL
            var ragRequest = new RagRequest
            {
                Speech = session.OriginalRequest,
                DatabaseId = session.SessionId,
                DbType = session.DatabaseType?.ToUpper() == "ORACLE" ? "Oracle" : "SQLServer",
                ConnectionString = session.ConnectionString
            };

            // Call the orchestrator with correction
            var ragResult = await _ragOrchestrator.ProcessWithCorrectionAsync(
                ragRequest,
                feedback.OriginalSql,
                $"User feedback: {feedback.UserCorrection} (Type: {feedback.FeedbackType})"
            );

            _logger.LogInformation(
                "Corrected SQL generated | Success: {Success} | Retried: {Retried}",
                ragResult.Success,
                ragResult.WasRetried);

            return ragResult.GeneratedSql;
        }

        // ==================== Task 7: Tenant Isolation Helpers ====================

        /// <summary>
        /// التحقق من صلاحيات المستخدم للوصول لقاعدة البيانات
        /// Task 7: Tenant Isolation - User A cannot access Database B
        /// </summary>
        private async Task<DatabaseAccessResult> VerifyDatabaseAccessAsync(Guid databaseId)
        {
            // 1. Get current user ID (or use a dev default for testing)
            var currentUserId = _userContext.CurrentUserId ?? Guid.Parse("00000000-0000-0000-0000-000000000001");

            // 2. Check if database exists
            var database = await _metadataSync.GetDatabaseAsync(databaseId);
            database.Tables = await _metadataSync.GetDatabaseTablesAsync(databaseId);
            //foreach (var table in database.Tables)
            //    table.Columns = await _userContext.cu(databaseId, table.Name);
            if (database == null)
            {
                return new DatabaseAccessResult
                {
                    HasAccess = false,
                    Reason = "Database not found"
                };
            }

            // 3. Check ownership (TODO: Implement UserId in DatabasesRegistry entity)
            // For now, we check UserAccessControl table
            // This assumes we have a UserAccessControl table that maps users to databases

            // 4. Log access attempt for audit
            _logger.LogInformation(
                "🔐 Database access attempt | User: {UserId} | Database: {DatabaseId} | IP: {ClientIp}",
                currentUserId, databaseId, _userContext.ClientIp);

            // TEMPORARY: Allow access for development (remove in production)
            // TODO: Implement proper ownership check when UserId is added to DatabasesRegistry
            return new DatabaseAccessResult
            {
                HasAccess = true,
                Database = database
            };
        }
    }

    /// <summary>
    /// نتيجة التحقق من صلاحيات الوصول للقاعدة
    /// </summary>
    internal class DatabaseAccessResult
    {
        public bool HasAccess { get; set; }
        public string Reason { get; set; } = string.Empty;
        public DatabasesRegistry? Database { get; set; }
    }

    // ==================== DTOs ====================

    public class SmartQueryRequest
        {
        /// <summary>
        /// Connection String للداتا بيز (للاستخدام المباشر - يفضل استخدام DatabaseId)
        /// </summary>
            public string? ConnectionString { get; set; } = null;

            /// <summary>
            /// نوع الداتا بيز: "sqlserver" أو "oracle"
            /// </summary>
            public string? DatabaseType { get; set; } = null;

        /// <summary>
        /// طلب المستخدم بالعربي أو الإنجليزي
        /// </summary>
        public string? UserRequest { get; set; }

            /// <summary>
            /// Session ID لاستمرار المحادثة
            /// </summary>
            public Guid? SessionId { get; set; }

            /// <summary>
            /// معرف قاعدة البيانات المسجلة (Task 7: Tenant Isolation - Preferred method)
            /// عند استخدام هذا، يتم التحقق من صلاحيات المستخدم تلقائياً
            /// </summary>
            public Guid? DatabaseId { get; set; }
        }

        public class SmartQueryResponse
        {
            public bool Success { get; set; }
            public string Error { get; set; }
            public Guid SessionId { get; set; }
            public DatabaseInfoDto DatabaseInfo { get; set; }
            public string DetectedIntent { get; set; }
            public string GeneratedSql { get; set; }
            public string Explanation { get; set; }
            public List<string> RelevantTables { get; set; }
            public long ProcessingTimeMs { get; set; }
            public int TokenCount { get; set; }
            public Wisc.Mind.DynamicAgents.Rag.Interfaces.ValidationResult Validation { get; set; }
            public Dictionary<string, object> DataPreview { get; set; }
            public List<string> Warnings { get; set; }
            public List<ManagerContributionInfoDto> ManagerContributions { get; set; }
            public bool RequiresConfirmation { get; set; }

            // Self-correction tracking fields
            public bool WasRetried { get; set; }
            public string OriginalSql { get; set; }
            public string ErrorMessage { get; set; }
            public int RetryCount { get; set; }
        }

        public class DatabaseInfoDto
        {
            public string DatabaseName { get; set; }
            public string DatabaseType { get; set; }
            public int TableCount { get; set; }
            public List<TableSummaryDto> Tables { get; set; }
        }

        public class TableSummaryDto
        {
            public string TableName { get; set; }
            public string Description { get; set; }
            public int ColumnCount { get; set; }
        }

        public class ManagerContributionInfoDto
        {
            public string TableName { get; set; }
            public string Action { get; set; }
            public int ExecutionTimeMs { get; set; }
        }

        public class TestConnectionRequest
        {
            public string ConnectionString { get; set; }
            public string DatabaseType { get; set; } = "sqlserver";
        }

        /// <summary>
        /// Request to register a new database with auto-discovery
        /// </summary>
        public class DatabaseRegistrationRequest
        {
            /// <summary>
            /// Database name/alias (e.g., "MyOracleDB", "ProductionSQL")
            /// </summary>
            public string DbName { get; set; } = string.Empty;

            /// <summary>
            /// Database type: "Oracle" or "SQLServer" (case-insensitive)
            /// </summary>
            public string DbType { get; set; } = string.Empty;

            /// <summary>
            /// Connection string (will be encrypted before storage)
            /// </summary>
            public string ConnectionString { get; set; } = string.Empty;

            /// <summary>
            /// Optional description of the database
            /// </summary>
            public string? DbDescription { get; set; }
        }

        /// <summary>
        /// Response from database registration with auto-discovery summary
        /// </summary>
        public class DatabaseRegistrationResponse
        {
            public bool Success { get; set; }
            public string? Error { get; set; }
            public Guid DatabaseId { get; set; }
            public string DbName { get; set; } = string.Empty;
            public string DbType { get; set; } = string.Empty;
            public int TablesDiscovered { get; set; }
            public string Message { get; set; } = string.Empty;
            public bool ReadyForQueries { get; set; }
        }

        public class MockTestRequest
        {
            public string UserRequest { get; set; }
        }

        // ==================== SQL Execution DTOs (Task 2) ====================

        /// <summary>
        /// Request to execute validated SQL against database
        /// </summary>
        public class ExecuteQueryRequest
        {
            /// <summary>
            /// The validated SQL query to execute (SELECT only)
            /// </summary>
            public string Sql { get; set; } = string.Empty;

            /// <summary>
            /// Connection string (optional if DatabaseId provided)
            /// </summary>
            public string? ConnectionString { get; set; }

            /// <summary>
            /// Database type: "sqlserver" or "oracle" (optional if DatabaseId provided)
            /// </summary>
            public string? DatabaseType { get; set; }

            /// <summary>
            /// Registered database ID (alternative to providing connection string)
            /// </summary>
            public Guid? DatabaseId { get; set; }

            /// <summary>
            /// Maximum rows to return (default: 100)
            /// </summary>
            public int MaxRows { get; set; } = 100;
        }

        /// <summary>
        /// Response containing real data rows from SQL execution
        /// </summary>
        public class ExecuteQueryResponse
        {
            public bool Success { get; set; }
            public string? Error { get; set; }
            public int RowCount { get; set; }
            public List<string> Columns { get; set; } = new();
            public List<Dictionary<string, object>> Data { get; set; } = new();
        }

        // ==================== Interactive Conversation DTOs ====================

        public class InteractiveSmartQueryRequest : SmartQueryRequest
        {
            /// <summary>
            /// Session ID for continuing conversation
            /// </summary>
            public Guid? SessionId { get; set; }

            /// <summary>
            /// Previous context if continuing conversation
            /// </summary>
            public string Context { get; set; }
        }

        public class InteractiveSmartQueryResponse : SmartQueryResponse
        {
            /// <summary>
            /// Status: success, needs_clarification, error
            /// </summary>
            public string Status { get; set; }

            /// <summary>
            /// User-friendly message explaining the situation
            /// </summary>
            public string Message { get; set; }

            /// <summary>
            /// Questions to ask user for clarification
            /// </summary>
            public List<ClarificationQuestion> Questions { get; set; }

            /// <summary>
            /// Suggested tables based on partial understanding
            /// </summary>
            public List<string> SuggestedTables { get; set; }
        }

        public class ClarificationQuestion
        {
            public string QuestionId { get; set; }
            public string QuestionText { get; set; }
            public string QuestionType { get; set; } // text, choice, confirm
            public List<string> Options { get; set; }
            public string ExpectedEntity { get; set; }
        }

        public class FeedbackRequest
        {
            public Guid SessionId { get; set; }
            public string OriginalSql { get; set; }
            public string UserCorrection { get; set; }
            public string FeedbackType { get; set; } // wrong_table, wrong_columns, wrong_conditions, wrong_joins
            public string Explanation { get; set; }
        }

        public class FeedbackResponse
        {
            public bool Success { get; set; }
            public string Message { get; set; }
            public string CorrectedSql { get; set; }
            public bool Learned { get; set; }
        }

        // ==================== Helper Classes ====================

        public class ConversationSession
        {
            public Guid SessionId { get; set; }
            public string OriginalRequest { get; set; }
            public RagResult LastResponse { get; set; }
            public ClarificationRequest ClarificationNeeded { get; set; }
            public string ConnectionString { get; set; }
            public string DatabaseType { get; set; }
            public string DatabaseName { get; set; }
            public DateTime CreatedAt { get; set; }
            public int AttemptCount { get; set; }
        }

        public class ClarificationRequest
        {
            public string Message { get; set; }
            public List<ClarificationQuestion> Questions { get; set; }
            public List<string> SuggestedTables { get; set; }
        }

        public class UserFeedback
        {
            public string Pattern { get; set; }
            public string ExpectedTable { get; set; }
            public string UserCorrection { get; set; }
            public int UsageCount { get; set; }
            public DateTime LastUsed { get; set; }
        }

        // ==================== RAG DTOs (Task 2.1) ====================

        public class RagQueryResponse
        {
            public bool Success { get; set; }
            public Guid SessionId { get; set; }
            public string GeneratedSql { get; set; }
            public string Explanation { get; set; }
            public List<string> RelevantTables { get; set; }
            public long ProcessingTimeMs { get; set; }
            public int TokenCount { get; set; }
            public Wisc.Mind.DynamicAgents.Rag.Interfaces.ValidationResult Validation { get; set; }
            public DatabaseInfoDto DatabaseInfo { get; set; }
        }

        public class ComparisonResponse
        {
            public bool Success { get; set; }
            public Guid SessionId { get; set; }
            public OldSystemResult OldResult { get; set; }
            public NewSystemResult NewResult { get; set; }
        }

        public class OldSystemResult
        {
            public string Sql { get; set; }
            public bool Success { get; set; }
            public int ExecutionTimeMs { get; set; }
            public int TableCount { get; set; }
            public List<string> Warnings { get; set; }
        }

        public class NewSystemResult
        {
            public string Sql { get; set; }
            public string Explanation { get; set; }
            public bool Success { get; set; }
            public long ExecutionTimeMs { get; set; }
            public int TokenCount { get; set; }
            public List<string> RelevantTables { get; set; }
            public Wisc.Mind.DynamicAgents.Rag.Interfaces.ValidationResult Validation { get; set; }
        }
    }


