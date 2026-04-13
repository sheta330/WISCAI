using Microsoft.EntityFrameworkCore;
using Wisc.Mind.Infrastructure.Data;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.DynamicAgents.Managers;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// تنفيذ خدمة مزامنة Metadata
    /// تقوم بسحب Schema من قواعد البيانات الخارجية وتخزينها في DatabaseTables و TableColumns
    /// </summary>
    public class MetadataSyncService : IMetadataSyncService
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly IDatabaseSchemaReader _schemaReader;
        private readonly ISecureConnectionStringService _secureCs; // Task 8
        private readonly ILogger<MetadataSyncService> _logger;

        public MetadataSyncService(
            WiscMindDbContext dbContext,
            IDatabaseSchemaReader schemaReader,
            ISecureConnectionStringService secureCs, // Task 8
            ILogger<MetadataSyncService> logger)
        {
            _dbContext = dbContext;
            _schemaReader = schemaReader;
            _secureCs = secureCs;
            _logger = logger;
        }

        /// <summary>
        /// مزامنة Schema جديد من Connection String
        /// </summary>
        public async Task<Guid> SyncSchemaAsync(
            string connectionString, 
            string dbType, 
            string dbName,
            string? dbDescription = null)
        {
            _logger.LogInformation(
                "🔄 Starting metadata sync | DB: {DbName} | Type: {DbType}",
                dbName, dbType);

            // 1. التحقق من الاتصال
            var canConnect = await _schemaReader.TestConnectionAsync(connectionString, dbType);
            if (!canConnect)
            {
                throw new InvalidOperationException($"Failed to connect to database '{dbName}'. Please check connection string.");
            }

            // 2. إنشاء Database Registry
            // Task 8: تشفير Connection String قبل التخزين
            var encryptedConnectionString = _secureCs.Encrypt(connectionString);

            var database = new DatabasesRegistry
            {
                Id = Guid.NewGuid(),
                DbName = dbName,
                DbType = NormalizeDbType(dbType),
                ConnectionString = encryptedConnectionString, // Task 8: مشفر
                DbDescription = dbDescription
            };

            await _dbContext.DatabasesRegistry.AddAsync(database);
            _logger.LogDebug("🔐 Connection string encrypted and stored for database: {DbName}", dbName);

            // 3. قراءة Schema من قاعدة البيانات
            var tables = await _schemaReader.ReadTablesAsync(connectionString, dbType);
            var relationships = await _schemaReader.ReadRelationshipsAsync(connectionString, dbType);

            _logger.LogInformation(
                "📊 Found {TableCount} tables and {RelationshipCount} relationships",
                tables.Count, relationships.Count);

            // 4. تخزين الجداول والأعمدة
            var tableIdMap = new Dictionary<string, Guid>(); // لتتبع ID الجداول الجديدة

            foreach (var tableInfo in tables)
            {
                var table = new DatabaseTable
                {
                    Id = Guid.NewGuid(),
                    DatabaseId = database.Id,
                    TableName = tableInfo.TableName,
                    TableDescription = tableInfo.Description,
                    DescriptionSource = string.IsNullOrWhiteSpace(tableInfo.Description) || tableInfo.Description.StartsWith("Table ")
                        ? DescriptionSource.Unknown
                        : DescriptionSource.ImportedFromDb,
                    IsCore = tableInfo.IsCore,
                    CreatedAt = DateTime.UtcNow
                };

                await _dbContext.DatabaseTables.AddAsync(table);
                tableIdMap[tableInfo.TableName] = table.Id;

                // إضافة الأعمدة
                if (tableInfo.Columns?.Any() == true)
                {
                    foreach (var colInfo in tableInfo.Columns)
                    {
                        var column = new TableColumn
                        {
                            Id = Guid.NewGuid(),
                            TableId = table.Id,
                            ColumnName = colInfo.ColumnName,
                            DataType = colInfo.DataType,
                            ColumnDescription = colInfo.Description,
                            DescriptionSource = string.IsNullOrWhiteSpace(colInfo.Description) || colInfo.Description == colInfo.ColumnName
                                ? DescriptionSource.Unknown
                                : DescriptionSource.ImportedFromDb,
                            IsPrimaryKey = colInfo.IsPrimaryKey,
                            IsForeignKey = colInfo.IsForeignKey,
                            IsSensitive = IsSensitiveColumn(colInfo.ColumnName),
                            // Phase 1-A: Persist constraint metadata for AI DML Safety
                            IsNullable = colInfo.IsNullable,
                            DefaultValue = colInfo.DefaultValue,
                            CheckConstraint = colInfo.CheckConstraint,
                            CreatedAt = DateTime.UtcNow
                        };

                        await _dbContext.TableColumns.AddAsync(column);
                    }
                }
            }

            // 5. تخزين العلاقات بين الجداول
            foreach (var relInfo in relationships)
            {
                // نحتاج لإيجاد TableIds للجداول المشاركة
                if (tableIdMap.TryGetValue(relInfo.SourceTableName, out var sourceTableId) &&
                    tableIdMap.TryGetValue(relInfo.TargetTableName, out var targetTableId))
                {
                    var relationship = new TableRelationship
                    {
                        Id = Guid.NewGuid(),
                        SourceTableId = sourceTableId,
                        TargetTableId = targetTableId,
                        JoinCondition = relInfo.JoinCondition,
                        IsOptimizedPath = relInfo.IsOptimizedPath,
                        CreatedAt = DateTime.UtcNow
                    };

                    await _dbContext.TableRelationships.AddAsync(relationship);
                }
                else
                {
                    _logger.LogWarning(
                        "⚠️ Could not map relationship: {Source} -> {Target}",
                        relInfo.SourceTableName, relInfo.TargetTableName);
                }
            }

            // 6. حفظ التغييرات
            _logger.LogInformation("💾 Saving to database... Connection: {Database}", _dbContext.Database.GetDbConnection().Database);
            await _dbContext.SaveChangesAsync();

            _logger.LogInformation(
                "✅ Metadata sync completed | DatabaseId: {DatabaseId} | Tables: {TableCount} | Relationships: {RelationshipCount}",
                database.Id, tables.Count, relationships.Count);

            // 🧠 Trigger Adaptive Metadata Enrichment as background task
            MetadataEnrichmentBackgroundService.QueueForEnrichment(
                database.Id,
                EnrichmentType.Initial,
                triggerSource: "InitialSync");

            _logger.LogInformation(
                "🧠 Queued metadata enrichment for database {DatabaseId}",
                database.Id);

            return database.Id;
        }

        /// <summary>
        /// تحديث Schema لقاعدة موجودة (Soft Refresh)
        /// </summary>
        public async Task<bool> RefreshSchemaAsync(Guid databaseId)
        {
            _logger.LogInformation("🔄 Refreshing schema for DatabaseId: {DatabaseId}", databaseId);

            // 1. جلب معلومات القاعدة
            var database = await _dbContext.DatabasesRegistry
                .FirstOrDefaultAsync(d => d.Id == databaseId);

            if (database == null)
            {
                _logger.LogError("Database {DatabaseId} not found", databaseId);
                return false;
            }

            // 2. فك تشفير Connection String (Task 8)
            var decryptionResult = _secureCs.Decrypt(database.ConnectionString);
            if (!decryptionResult.Success)
            {
                _logger.LogError("Failed to decrypt connection string for database {DatabaseId}: {Error}",
                    databaseId, decryptionResult.Error);
                return false;
            }

            var plainConnectionString = decryptionResult.ConnectionString!;

            // 3. التحقق من الاتصال
            var canConnect = await _schemaReader.TestConnectionAsync(
                plainConnectionString,
                database.DbType);

            if (!canConnect)
            {
                _logger.LogError("Failed to connect to database {DatabaseId} for refresh", databaseId);
                return false;
            }

            // 4. قراءة Schema الحالي من المصدر
            var currentTables = await _schemaReader.ReadTablesAsync(
                plainConnectionString,
                database.DbType);
            var currentRelationships = await _schemaReader.ReadRelationshipsAsync(
                plainConnectionString,
                database.DbType);

            // Task 8: Clear plain connection string from memory as soon as possible
            plainConnectionString = null;
            GC.Collect();

            // 4. جلب Schema المخزن
            var existingTables = await _dbContext.DatabaseTables
                .Where(t => t.DatabaseId == databaseId)
                .Include(t => t.Columns)
                .ToListAsync();

            var existingRelationships = await _dbContext.TableRelationships
                .Where(r => existingTables.Select(t => t.Id).Contains(r.SourceTableId) ||
                           existingTables.Select(t => t.Id).Contains(r.TargetTableId))
                .ToListAsync();

            // 5. مقارنة وتطبيق التغييرات
            var syncResult = await ApplySchemaChangesAsync(
                databaseId, 
                currentTables, 
                currentRelationships,
                existingTables, 
                existingRelationships);

            _logger.LogInformation(
                "✅ Schema refresh completed | Added: {Added} tables | Modified: {Modified} | Deleted: {Deleted}",
                syncResult.Added, syncResult.Modified, syncResult.Deleted);

            // 🧠 Trigger enrichment for new/modified tables
            if (syncResult.Added > 0 || syncResult.Modified > 0)
            {
                MetadataEnrichmentBackgroundService.QueueForEnrichment(
                    databaseId,
                    EnrichmentType.Initial,
                    triggerSource: "SchemaRefresh");

                _logger.LogInformation(
                    "🧠 Queued metadata enrichment for database {DatabaseId} (after refresh)",
                    databaseId);
            }

            return true;
        }

        /// <summary>
        /// الحصول على معلومات قاعدة بيانات
        /// </summary>
        public async Task<DatabasesRegistry?> GetDatabaseAsync(Guid databaseId)
        {
            var DB = await _dbContext.DatabasesRegistry
                .FirstOrDefaultAsync(d => d.Id == databaseId);
            var tables = await _dbContext.DatabaseTables.Where(s=>s.DatabaseId == databaseId).ToListAsync();
            foreach (var table in tables)
            {
                table.Columns = await _dbContext.TableColumns.Where(s => s.TableId == table.Id).ToListAsync();
            }
            DB.Tables = tables;
            return DB;
        }

        /// <summary>
        /// قائمة جميع قواعد البيانات
        /// </summary>
        public async Task<List<DatabasesRegistry>> GetAllDatabasesAsync()
        {
            return await _dbContext.DatabasesRegistry
                .AsNoTracking()
                .ToListAsync();
        }

        /// <summary>
        /// حذف قاعدة بيانات وكل Metadata
        /// </summary>
        public async Task<bool> DeleteDatabaseAsync(Guid databaseId)
        {
            var database = await _dbContext.DatabasesRegistry
                .FirstOrDefaultAsync(d => d.Id == databaseId);

            if (database == null)
                return false;

            // حذف العلاقات المرتبطة بالجداول
            var tableIds = await _dbContext.DatabaseTables
                .Where(t => t.DatabaseId == databaseId)
                .Select(t => t.Id)
                .ToListAsync();

            var relationships = await _dbContext.TableRelationships
                .Where(r => tableIds.Contains(r.SourceTableId) || tableIds.Contains(r.TargetTableId))
                .ToListAsync();

            _dbContext.TableRelationships.RemoveRange(relationships);

            // حذف الأعمدة والجداول (سيتم الحذف التلقائي بسبب Cascade Delete إذا تم إعداده)
            var tables = await _dbContext.DatabaseTables
                .Where(t => t.DatabaseId == databaseId)
                .Include(t => t.Columns)
                .ToListAsync();

            _dbContext.DatabaseTables.RemoveRange(tables);
            _dbContext.DatabasesRegistry.Remove(database);

            await _dbContext.SaveChangesAsync();

            _logger.LogInformation("🗑️ Database {DatabaseId} and all metadata deleted", databaseId);
            return true;
        }

        /// <summary>
        /// Get all tables for a specific database
        /// </summary>
        public async Task<List<DatabaseTable>> GetDatabaseTablesAsync(Guid databaseId)
        {
            return await _dbContext.DatabaseTables
                .AsNoTracking()
                .Where(t => t.DatabaseId == databaseId)
                .ToListAsync();
        }

        // ==================== Private Helpers ====================

        private string NormalizeDbType(string dbType)
        {
            var normalized = dbType.ToLower().Trim();
            return normalized switch
            {
                "sqlserver" or "mssql" => "SQLServer",
                "oracle" => "Oracle",
                _ => throw new NotSupportedException($"Database type '{dbType}' not supported")
            };
        }

        private bool IsSensitiveColumn(string columnName)
        {
            var sensitiveKeywords = new[] 
            { 
                "password", "secret", "token", "credit", "ssn", "nationalid",
                "pwd", "pass", "apikey", "api_key", "auth", "credential"
            };
            
            return sensitiveKeywords.Any(k => columnName.ToLower().Contains(k));
        }

        private async Task<SchemaSyncResult> ApplySchemaChangesAsync(
            Guid databaseId,
            List<TableSchemaInfo> currentTables,
            List<TableRelationshipInfo> currentRelationships,
            List<DatabaseTable> existingTables,
            List<TableRelationship> existingRelationships)
        {
            var result = new SchemaSyncResult();
            var tableIdMap = new Dictionary<string, Guid>();

            // 1. معالجة الجداول الجديدة والمحدثة
            foreach (var currentTable in currentTables)
            {
                var existingTable = existingTables.FirstOrDefault(t => 
                    t.TableName.Equals(currentTable.TableName, StringComparison.OrdinalIgnoreCase));

                if (existingTable == null)
                {
                    // جدول جديد
                    var newTable = new DatabaseTable
                    {
                        Id = Guid.NewGuid(),
                        DatabaseId = databaseId,
                        TableName = currentTable.TableName,
                        TableDescription = currentTable.Description,
                        IsCore = currentTable.IsCore,
                        CreatedAt = DateTime.UtcNow
                    };

                    await _dbContext.DatabaseTables.AddAsync(newTable);
                    tableIdMap[currentTable.TableName] = newTable.Id;
                    result.Added++;

                    // إضافة الأعمدة
                    if (currentTable.Columns?.Any() == true)
                    {
                        foreach (var col in currentTable.Columns)
                        {
                            await _dbContext.TableColumns.AddAsync(new TableColumn
                            {
                                Id = Guid.NewGuid(),
                                TableId = newTable.Id,
                                ColumnName = col.ColumnName,
                                DataType = col.DataType,
                                ColumnDescription = col.Description,
                                IsPrimaryKey = col.IsPrimaryKey,
                                IsForeignKey = col.IsForeignKey,
                                IsSensitive = IsSensitiveColumn(col.ColumnName),
                                // Phase 1-A: Constraint metadata for AI DML Safety
                                IsNullable = col.IsNullable,
                                DefaultValue = col.DefaultValue,
                                CheckConstraint = col.CheckConstraint,
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                }
                else
                {
                    // تحديث جدول موجود
                    tableIdMap[currentTable.TableName] = existingTable.Id;
                    existingTable.UpdatedAt = DateTime.UtcNow;

                    // مقارنة وتحديث الأعمدة
                    if (currentTable.Columns?.Any() == true)
                    {
                        foreach (var col in currentTable.Columns)
                        {
                            var existingCol = existingTable.Columns?.FirstOrDefault(c =>
                                c.ColumnName.Equals(col.ColumnName, StringComparison.OrdinalIgnoreCase));

                            if (existingCol == null)
                            {
                                // عمود جديد
                                await _dbContext.TableColumns.AddAsync(new TableColumn
                                {
                                    Id = Guid.NewGuid(),
                                    TableId = existingTable.Id,
                                    ColumnName = col.ColumnName,
                                    DataType = col.DataType,
                                    ColumnDescription = col.Description,
                                    IsPrimaryKey = col.IsPrimaryKey,
                                    IsForeignKey = col.IsForeignKey,
                                    IsSensitive = IsSensitiveColumn(col.ColumnName),
                                    // Phase 1-A: Constraint metadata for AI DML Safety
                                    IsNullable = col.IsNullable,
                                    DefaultValue = col.DefaultValue,
                                    CheckConstraint = col.CheckConstraint,
                                    CreatedAt = DateTime.UtcNow
                                });
                                result.Modified++;
                            }
                            else
                            {
                                // تحديث عمود موجود
                                existingCol.DataType = col.DataType;
                                existingCol.ColumnDescription = col.Description;
                                existingCol.IsPrimaryKey = col.IsPrimaryKey;
                                existingCol.IsForeignKey = col.IsForeignKey;
                                // Phase 1-A: Update constraint metadata for AI DML Safety
                                existingCol.IsNullable = col.IsNullable;
                                existingCol.DefaultValue = col.DefaultValue;
                                existingCol.CheckConstraint = col.CheckConstraint;
                                existingCol.UpdatedAt = DateTime.UtcNow;
                            }
                        }
                    }
                }
            }

            // 2. تحديث العلاقات
            _dbContext.TableRelationships.RemoveRange(existingRelationships);

            foreach (var rel in currentRelationships)
            {
                if (tableIdMap.TryGetValue(rel.SourceTableName, out var sourceId) &&
                    tableIdMap.TryGetValue(rel.TargetTableName, out var targetId))
                {
                    await _dbContext.TableRelationships.AddAsync(new TableRelationship
                    {
                        Id = Guid.NewGuid(),
                        SourceTableId = sourceId,
                        TargetTableId = targetId,
                        JoinCondition = rel.JoinCondition,
                        IsOptimizedPath = rel.IsOptimizedPath,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            await _dbContext.SaveChangesAsync();
            return result;
        }
    }

    /// <summary>
    /// نتيجة مزامنة Schema
    /// </summary>
    internal class SchemaSyncResult
    {
        public int Added { get; set; }
        public int Modified { get; set; }
        public int Deleted { get; set; }
    }
}
