using Microsoft.Data.SqlClient;
using Oracle.ManagedDataAccess.Client;
using Wisc.Mind.DynamicAgents.Managers;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// قارئ سكيما قاعدة البيانات - بيقرا الجداول والأعمدة من SQL Server أو Oracle
    /// </summary>
    public interface IDatabaseSchemaReader
    {
        Task<List<TableSchemaInfo>> ReadTablesAsync(string connectionString, string databaseType);
        Task<List<TableRelationshipInfo>> ReadRelationshipsAsync(string connectionString, string databaseType);
        Task<bool> TestConnectionAsync(string connectionString, string databaseType);
    }

    public class DatabaseSchemaReader : IDatabaseSchemaReader
    {
        private readonly ILogger<DatabaseSchemaReader> _logger;

        public DatabaseSchemaReader(ILogger<DatabaseSchemaReader> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// قراءة الجداول من قاعدة البيانات
        /// </summary>
        public async Task<List<TableSchemaInfo>> ReadTablesAsync(string connectionString, string databaseType)
        {
            _logger.LogInformation(
                "📖 Reading schema from {DatabaseType}...",
                databaseType);

            var tables = new List<TableSchemaInfo>();

            try
            {
                if (databaseType.ToLower() == "sqlserver" || databaseType.ToLower() == "mssql")
                {
                    tables = await ReadSqlServerSchemaAsync(connectionString);
                }
                else if (databaseType.ToLower() == "oracle")
                {
                    tables = await ReadOracleSchemaAsync(connectionString);
                }
                else
                {
                    throw new NotSupportedException($"Database type '{databaseType}' not supported. Use 'sqlserver' or 'oracle'.");
                }

                _logger.LogInformation(
                    "✅ Read {TableCount} tables from database",
                    tables.Count);

                return tables;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to read database schema");
                throw;
            }
        }

        /// <summary>
        /// قراءة العلاقات بين الجداول
        /// </summary>
        public async Task<List<TableRelationshipInfo>> ReadRelationshipsAsync(string connectionString, string databaseType)
        {
            var relationships = new List<TableRelationshipInfo>();

            try
            {
                if (databaseType.ToLower() == "sqlserver" || databaseType.ToLower() == "mssql")
                {
                    relationships = await ReadSqlServerRelationshipsAsync(connectionString);
                }
                else if (databaseType.ToLower() == "oracle")
                {
                    relationships = await ReadOracleRelationshipsAsync(connectionString);
                }

                _logger.LogInformation(
                    "🔗 Found {RelationshipCount} relationships",
                    relationships.Count);

                return relationships;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read relationships (non-critical)");
                return relationships;
            }
        }

        /// <summary>
        /// اختبار الاتصال
        /// </summary>
        public async Task<bool> TestConnectionAsync(string connectionString, string databaseType)
        {
            try
            {
                if (databaseType.ToLower() == "sqlserver" || databaseType.ToLower() == "mssql")
                {
                    using var conn = new SqlConnection(connectionString);
                    await conn.OpenAsync();
                    return true;
                }
                else if (databaseType.ToLower() == "oracle")
                {
                    using var conn = new OracleConnection(connectionString);
                    await conn.OpenAsync();
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Connection test failed");
                return false;
            }
        }

        // ==================== SQL Server ====================

        private async Task<List<TableSchemaInfo>> ReadSqlServerSchemaAsync(string connectionString)
        {
            var tables = new List<TableSchemaInfo>();

            using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();

            // جلب الجداول
            var tableQuery = @"
                SELECT 
                    t.TABLE_SCHEMA,
                    t.TABLE_NAME,
                    ep.value AS TABLE_DESCRIPTION
                FROM INFORMATION_SCHEMA.TABLES t
                LEFT JOIN sys.extended_properties ep 
                    ON ep.major_id = OBJECT_ID(t.TABLE_SCHEMA + '.' + t.TABLE_NAME)
                    AND ep.minor_id = 0
                    AND ep.name = 'MS_Description'
                WHERE t.TABLE_TYPE = 'BASE TABLE'
                ORDER BY t.TABLE_NAME";

            using (var cmd = new SqlCommand(tableQuery, conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    tables.Add(new TableSchemaInfo
                    {
                        Id = Guid.NewGuid(),
                        TableName = reader["TABLE_NAME"].ToString(),
                        Description = reader["TABLE_DESCRIPTION"]?.ToString() ?? $"Table {reader["TABLE_NAME"]}",
                        IsCore = false // ممكن نحدد الجداول الأساسية لاحقاً
                    });
                }
            }

            // جلب الأعمدة لكل جدول
            foreach (var table in tables)
            {
                table.Columns = await ReadSqlServerColumnsAsync(conn, table.TableName);
            }

            return tables;
        }

        private async Task<List<ColumnSchemaInfo>> ReadSqlServerColumnsAsync(SqlConnection conn, string tableName)
        {
            var columns = new List<ColumnSchemaInfo>();

            // Phase 1-A: Enhanced query to fetch constraint metadata for AI DML Safety
            var columnQuery = @"
                SELECT 
                    c.COLUMN_NAME,
                    c.DATA_TYPE,
                    c.IS_NULLABLE,
                    c.COLUMN_DEFAULT,
                    ep.value AS COLUMN_DESCRIPTION,
                    CASE WHEN pk.COLUMN_NAME IS NOT NULL THEN 1 ELSE 0 END AS IS_PRIMARY_KEY,
                    CASE WHEN fk.COLUMN_NAME IS NOT NULL THEN 1 ELSE 0 END AS IS_FOREIGN_KEY,
                    cc.definition AS CHECK_CONSTRAINT
                FROM INFORMATION_SCHEMA.COLUMNS c
                LEFT JOIN sys.extended_properties ep 
                    ON ep.major_id = OBJECT_ID(c.TABLE_SCHEMA + '.' + c.TABLE_NAME)
                    AND ep.minor_id = c.ORDINAL_POSITION
                    AND ep.name = 'MS_Description'
                LEFT JOIN (
                    SELECT ku.COLUMN_NAME, ku.TABLE_NAME
                    FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS tc
                    JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE ku ON tc.CONSTRAINT_NAME = ku.CONSTRAINT_NAME
                    WHERE tc.CONSTRAINT_TYPE = 'PRIMARY KEY'
                ) pk ON c.TABLE_NAME = pk.TABLE_NAME AND c.COLUMN_NAME = pk.COLUMN_NAME
                LEFT JOIN (
                    SELECT ku.COLUMN_NAME, ku.TABLE_NAME
                    FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS tc
                    JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE ku ON tc.CONSTRAINT_NAME = ku.CONSTRAINT_NAME
                    WHERE tc.CONSTRAINT_TYPE = 'FOREIGN KEY'
                ) fk ON c.TABLE_NAME = fk.TABLE_NAME AND c.COLUMN_NAME = fk.COLUMN_NAME
                LEFT JOIN sys.check_constraints cc
                    ON cc.parent_object_id = OBJECT_ID(c.TABLE_SCHEMA + '.' + c.TABLE_NAME)
                    AND cc.parent_column_id = c.ORDINAL_POSITION
                WHERE c.TABLE_NAME = @TableName
                ORDER BY c.ORDINAL_POSITION";

            using (var cmd = new SqlCommand(columnQuery, conn))
            {
                cmd.Parameters.AddWithValue("@TableName", tableName);
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        var isNullable = reader["IS_NULLABLE"]?.ToString()?.ToUpper() == "YES";
                        var defaultValue = reader["COLUMN_DEFAULT"]?.ToString();

                        columns.Add(new ColumnSchemaInfo
                        {
                            Id = Guid.NewGuid(),
                            ColumnName = reader["COLUMN_NAME"].ToString(),
                            DataType = reader["DATA_TYPE"].ToString(),
                            Description = reader["COLUMN_DESCRIPTION"]?.ToString() ?? reader["COLUMN_NAME"].ToString(),
                            IsPrimaryKey = Convert.ToInt32(reader["IS_PRIMARY_KEY"]) == 1,
                            IsForeignKey = Convert.ToInt32(reader["IS_FOREIGN_KEY"]) == 1,
                            IsSensitive = IsSensitiveColumn(reader["COLUMN_NAME"].ToString()),
                            // Phase 1-A: Constraint metadata for AI DML Safety
                            IsNullable = isNullable,
                            DefaultValue = defaultValue,
                            CheckConstraint = reader["CHECK_CONSTRAINT"]?.ToString()
                        });
                    }
                }
            }

            return columns;
        }

        private async Task<List<TableRelationshipInfo>> ReadSqlServerRelationshipsAsync(string connectionString)
        {
            var relationships = new List<TableRelationshipInfo>();

            using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();

            var query = @"
                SELECT 
                    fk.name AS FK_NAME,
                    tp.name AS PARENT_TABLE,
                    tr.name AS REFERENCED_TABLE,
                    parent_cols.name AS PARENT_COLUMN,
                    ref_cols.name AS REFERENCED_COLUMN
                FROM sys.foreign_keys fk
                INNER JOIN sys.tables tp ON fk.parent_object_id = tp.object_id
                INNER JOIN sys.tables tr ON fk.referenced_object_id = tr.object_id
                INNER JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id
                INNER JOIN sys.columns parent_cols ON fkc.parent_object_id = parent_cols.object_id AND fkc.parent_column_id = parent_cols.column_id
                INNER JOIN sys.columns ref_cols ON fkc.referenced_object_id = ref_cols.object_id AND fkc.referenced_column_id = ref_cols.column_id";

            using (var cmd = new SqlCommand(query, conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    relationships.Add(new TableRelationshipInfo
                    {
                        Id = Guid.NewGuid(),
                        SourceTableName = reader["PARENT_TABLE"].ToString(),
                        TargetTableName = reader["REFERENCED_TABLE"].ToString(),
                        JoinCondition = $"{reader["PARENT_TABLE"]}.{reader["PARENT_COLUMN"]} = {reader["REFERENCED_TABLE"]}.{reader["REFERENCED_COLUMN"]}",
                        IsOptimizedPath = true
                    });
                }
            }

            return relationships;
        }

        // ==================== Oracle ====================

        private async Task<List<TableSchemaInfo>> ReadOracleSchemaAsync(string connectionString)
        {
            var tables = new List<TableSchemaInfo>();

            using var conn = new OracleConnection(connectionString);
            await conn.OpenAsync();

            // جلب الجداول
            var tableQuery = @"
                SELECT 
                    t.TABLE_NAME,
                    c.COMMENTS AS TABLE_DESCRIPTION
                FROM USER_TABLES t
                LEFT JOIN USER_TAB_COMMENTS c ON t.TABLE_NAME = c.TABLE_NAME
                ORDER BY t.TABLE_NAME";

            using (var cmd = new OracleCommand(tableQuery, conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    tables.Add(new TableSchemaInfo
                    {
                        Id = Guid.NewGuid(),
                        TableName = reader["TABLE_NAME"].ToString(),
                        Description = reader["TABLE_DESCRIPTION"]?.ToString() ?? $"Table {reader["TABLE_NAME"]}",
                        IsCore = false
                    });
                }
            }

            // جلب الأعمدة
            foreach (var table in tables)
            {
                table.Columns = await ReadOracleColumnsAsync(conn, table.TableName);
            }

            return tables;
        }

        private async Task<List<ColumnSchemaInfo>> ReadOracleColumnsAsync(OracleConnection conn, string tableName)
        {
            var columns = new List<ColumnSchemaInfo>();

            // Phase 1-A: Enhanced query to fetch constraint metadata for AI DML Safety
            var columnQuery = @"
                SELECT 
                    c.COLUMN_NAME,
                    c.DATA_TYPE,
                    c.NULLABLE,
                    c.DATA_DEFAULT,
                    cm.COMMENTS AS COLUMN_DESCRIPTION,
                    CASE WHEN pk.COLUMN_NAME IS NOT NULL THEN 1 ELSE 0 END AS IS_PRIMARY_KEY,
                    cc.SEARCH_CONDITION AS CHECK_CONSTRAINT
                FROM USER_TAB_COLUMNS c
                LEFT JOIN USER_COL_COMMENTS cm ON c.TABLE_NAME = cm.TABLE_NAME AND c.COLUMN_NAME = cm.COLUMN_NAME
                LEFT JOIN (
                    SELECT cols.COLUMN_NAME, cols.TABLE_NAME
                    FROM USER_CONSTRAINTS cons
                    JOIN USER_CONS_COLUMNS cols ON cons.CONSTRAINT_NAME = cols.CONSTRAINT_NAME
                    WHERE cons.CONSTRAINT_TYPE = 'P'
                ) pk ON c.TABLE_NAME = pk.TABLE_NAME AND c.COLUMN_NAME = pk.COLUMN_NAME
                LEFT JOIN (
                    SELECT cols.COLUMN_NAME, cols.TABLE_NAME, cons.SEARCH_CONDITION
                    FROM USER_CONSTRAINTS cons
                    JOIN USER_CONS_COLUMNS cols ON cons.CONSTRAINT_NAME = cols.CONSTRAINT_NAME
                    WHERE cons.CONSTRAINT_TYPE = 'C'
                ) cc ON c.TABLE_NAME = cc.TABLE_NAME AND c.COLUMN_NAME = cc.COLUMN_NAME
                WHERE c.TABLE_NAME = :TableName
                ORDER BY c.COLUMN_ID";

            using (var cmd = new OracleCommand(columnQuery, conn))
            {
                cmd.Parameters.Add(new OracleParameter("TableName", tableName));
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        var isNullable = reader["NULLABLE"]?.ToString()?.ToUpper() == "Y";
                        var defaultValue = reader["DATA_DEFAULT"]?.ToString()?.Trim();

                        columns.Add(new ColumnSchemaInfo
                        {
                            Id = Guid.NewGuid(),
                            ColumnName = reader["COLUMN_NAME"].ToString(),
                            DataType = reader["DATA_TYPE"].ToString(),
                            Description = reader["COLUMN_DESCRIPTION"]?.ToString() ?? reader["COLUMN_NAME"].ToString(),
                            IsPrimaryKey = Convert.ToInt32(reader["IS_PRIMARY_KEY"]) == 1,
                            IsForeignKey = false, // Can be fetched from separate query
                            IsSensitive = IsSensitiveColumn(reader["COLUMN_NAME"].ToString()),
                            // Phase 1-A: Constraint metadata for AI DML Safety
                            IsNullable = isNullable,
                            DefaultValue = defaultValue,
                            CheckConstraint = reader["CHECK_CONSTRAINT"]?.ToString()
                        });
                    }
                }
            }

            return columns;
        }

        private async Task<List<TableRelationshipInfo>> ReadOracleRelationshipsAsync(string connectionString)
        {
            var relationships = new List<TableRelationshipInfo>();

            using var conn = new OracleConnection(connectionString);
            await conn.OpenAsync();

            var query = @"
                SELECT 
                    cons.CONSTRAINT_NAME,
                    cols.TABLE_NAME AS PARENT_TABLE,
                    cols.COLUMN_NAME AS PARENT_COLUMN,
                    ref_cols.TABLE_NAME AS REFERENCED_TABLE,
                    ref_cols.COLUMN_NAME AS REFERENCED_COLUMN
                FROM USER_CONSTRAINTS cons
                JOIN USER_CONS_COLUMNS cols ON cons.CONSTRAINT_NAME = cols.CONSTRAINT_NAME
                JOIN USER_CONS_COLUMNS ref_cols ON cons.R_CONSTRAINT_NAME = ref_cols.CONSTRAINT_NAME
                WHERE cons.CONSTRAINT_TYPE = 'R'";

            using (var cmd = new OracleCommand(query, conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    relationships.Add(new TableRelationshipInfo
                    {
                        Id = Guid.NewGuid(),
                        SourceTableName = reader["PARENT_TABLE"].ToString(),
                        TargetTableName = reader["REFERENCED_TABLE"].ToString(),
                        JoinCondition = $"{reader["PARENT_TABLE"]}.{reader["PARENT_COLUMN"]} = {reader["REFERENCED_TABLE"]}.{reader["REFERENCED_COLUMN"]}",
                        IsOptimizedPath = true
                    });
                }
            }

            return relationships;
        }

        // ==================== Helpers ====================

        private bool IsSensitiveColumn(string columnName)
        {
            var sensitiveKeywords = new[] { "password", "secret", "token", "credit", "ssn", "nationalid" };
            return sensitiveKeywords.Any(k => columnName.ToLower().Contains(k));
        }
    }
}
