using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Dapper;
using Npgsql;
using Oracle.ManagedDataAccess.Client;
using Wisc.Mind.Application.Interfaces;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// Smart Sync Engine - Performance-First Architecture
    /// Principles: Compiled Queries, Dapper for bulk, In-memory caching
    /// Target: <50ms per table metadata fetch
    /// </summary>
    public class SmartSyncEngine : ISmartSyncEngine
    {
        private readonly WiscMindDbContext _mindDb;
        private readonly ILogger<SmartSyncEngine> _logger;
        private readonly IPromptLogger _promptLogger;
        private readonly ISchemaCacheService _cacheService;

        public SmartSyncEngine(
            WiscMindDbContext mindDb, 
            ILogger<SmartSyncEngine> logger, 
            IPromptLogger promptLogger,
            ISchemaCacheService cacheService)
        {
            _mindDb = mindDb;
            _logger = logger;
            _promptLogger = promptLogger;
            _cacheService = cacheService;
        }

        public async Task<bool> RunSyncAsync(Guid databaseId)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var dbRegistry = await _mindDb.DatabasesRegistry.FindAsync(databaseId);
                if (dbRegistry == null) throw new Exception("Database configuration not found.");

                _logger.LogInformation("Starting sync for {DbName} ({DbType})", dbRegistry.DbName, dbRegistry.DbType);

                // Performance: Use Dapper for raw metadata extraction
                var rawColumns = await ExtractRawMetadataAsync(dbRegistry);
                
                // Performance: Bulk Upsert with Npgsql Binary Import
                await PerformBulkUpsertAsync(databaseId, rawColumns);

                // Invalidate cache after sync
                await _cacheService.InvalidateAsync(databaseId);
                _logger.LogInformation("Cache invalidated for database: {DatabaseId}", databaseId);

                stopwatch.Stop();
                
                // Log performance metrics
                await _promptLogger.LogSyncOperationAsync(new SyncLogEntry
                {
                    DatabaseId = databaseId,
                    DbName = dbRegistry.DbName,
                    RecordsProcessed = rawColumns.Count,
                    ExecutionTimeMs = stopwatch.ElapsedMilliseconds,
                    Timestamp = DateTime.UtcNow
                });

                return true;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                _logger.LogError(ex, "Failed to sync database metadata for {DatabaseId} in {ElapsedMs}ms", databaseId, stopwatch.ElapsedMilliseconds);
                return false;
            }
        }

        private async Task<List<RawColumnDto>> ExtractRawMetadataAsync(DatabasesRegistry registry)
        {
            var result = new List<RawColumnDto>();

            // Performance: Dynamic provider selection (SQL Server or Oracle)
            DbConnection connection;
            string query;

            if (registry.DbType.Equals("SQLServer", StringComparison.OrdinalIgnoreCase))
            {
                connection = new SqlConnection(registry.ConnectionString);
                query = MetadataQueries.SqlServerMetadataQuery;
            }
            else if (registry.DbType.Equals("Oracle", StringComparison.OrdinalIgnoreCase))
            {
                connection = new OracleConnection(registry.ConnectionString);
                query = MetadataQueries.OracleMetadataQuery.Replace(":SchemaName", "'AMRT'");
            }
            else
            {
                throw new NotSupportedException($"Database type '{registry.DbType}' is not supported.");
            }

            using (connection)
            {
                await connection.OpenAsync();
                // Performance: Dapper for lightning-fast reads
                var data = await connection.QueryAsync<RawColumnDto>(query);
                result.AddRange(data);
            }
            return result;
        }

        private async Task PerformBulkUpsertAsync(Guid databaseId, List<RawColumnDto> rawData)
        {
            _logger.LogInformation("Starting High-Performance Bulk Upsert for {Count} records...", rawData.Count);

            var pgConnectionString = _mindDb.Database.GetConnectionString();
            using var pgConnection = new NpgsqlConnection(pgConnectionString);
            await pgConnection.OpenAsync();

            using var transaction = await pgConnection.BeginTransactionAsync();

            try
            {
                // 1. Create temp table
                await pgConnection.ExecuteAsync(@"
                    CREATE TEMP TABLE TempTableColumns (
                        TableName VARCHAR(255), 
                        ColumnName VARCHAR(255), 
                        DataType VARCHAR(100), 
                        IsPrimaryKey BOOLEAN, 
                        IsForeignKey BOOLEAN
                    ) ON COMMIT DROP;", transaction: transaction);

                // 2. Bulk insert using Npgsql Binary Import (equivalent to SqlBulkCopy)
                using (var writer = await pgConnection.BeginBinaryImportAsync(
                    "COPY TempTableColumns (TableName, ColumnName, DataType, IsPrimaryKey, IsForeignKey) FROM STDIN (FORMAT BINARY)", 
                    cancellationToken: default))
                {
                    foreach (var row in rawData)
                    {
                        await writer.StartRowAsync();
                        await writer.WriteAsync(row.TableName);
                        await writer.WriteAsync(row.ColumnName);
                        await writer.WriteAsync(row.DataType);
                        await writer.WriteAsync(row.IsPrimaryKey);
                        await writer.WriteAsync(row.IsForeignKey);
                    }
                    await writer.CompleteAsync();
                }

                // 3. Upsert Tables first
                await pgConnection.ExecuteAsync(@"
                    INSERT INTO DatabaseTables (Id, DatabaseId, TableName, TableDescription, IsCore)
                    SELECT DISTINCT 
                        gen_random_uuid(),
                        @DatabaseId,
                        t.TableName,
                        NULL,
                        false
                    FROM TempTableColumns t
                    ON CONFLICT (DatabaseId, TableName) DO UPDATE SET
                        TableDescription = EXCLUDED.TableDescription,
                        UpdatedAt = NOW();
                ", new { DatabaseId = databaseId }, transaction: transaction);

                // 4. Upsert Columns with relationship to Tables
                await pgConnection.ExecuteAsync(@"
                    INSERT INTO TableColumns (Id, TableId, ColumnName, DataType, ColumnDescription, IsPrimaryKey, IsForeignKey, IsSensitive)
                    SELECT 
                        gen_random_uuid(),
                        dt.Id as TableId,
                        t.ColumnName,
                        t.DataType,
                        NULL as ColumnDescription,
                        t.IsPrimaryKey,
                        t.IsForeignKey,
                        false as IsSensitive
                    FROM TempTableColumns t
                    JOIN DatabaseTables dt ON dt.TableName = t.TableName AND dt.DatabaseId = @DatabaseId
                    ON CONFLICT (TableId, ColumnName) DO UPDATE SET
                        DataType = EXCLUDED.DataType,
                        IsPrimaryKey = EXCLUDED.IsPrimaryKey,
                        IsForeignKey = EXCLUDED.IsForeignKey,
                        UpdatedAt = NOW();
                ", new { DatabaseId = databaseId }, transaction: transaction);

                await transaction.CommitAsync();
                _logger.LogInformation("Bulk Upsert completed successfully.");
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Bulk Upsert failed - transaction rolled back.");
                throw;
            }
        }

        public class RawColumnDto 
        { 
            public string TableName { get; set; } = ""; 
            public string ColumnName { get; set; } = ""; 
            public string DataType { get; set; } = ""; 
            public bool IsPrimaryKey { get; set; } 
            public bool IsForeignKey { get; set; } 
        }
    }
}