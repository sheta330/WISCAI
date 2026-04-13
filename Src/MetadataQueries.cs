namespace Wisc.Mind.Infrastructure.Data
{
    public static class MetadataQueries
    {
        // استعلام SQL Server (يعتمد على system views)
        public const string SqlServerMetadataQuery = @"
            SELECT 
                t.name AS TableName,
                c.name AS ColumnName,
                ty.name AS DataType,
                CAST(CASE WHEN ic.object_id IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS IsPrimaryKey,
                CAST(CASE WHEN fk.parent_object_id IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS IsForeignKey
            FROM sys.tables t
            INNER JOIN sys.columns c ON t.object_id = c.object_id
            INNER JOIN sys.types ty ON c.user_type_id = ty.user_type_id
            LEFT JOIN sys.indexes i ON t.object_id = i.object_id AND i.is_primary_key = 1
            LEFT JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id AND c.column_id = ic.column_id
            LEFT JOIN sys.foreign_key_columns fk ON t.object_id = fk.parent_object_id AND c.column_id = fk.parent_column_id
            WHERE t.is_ms_shipped = 0
            ORDER BY t.name, c.column_id;";

        // استعلام Oracle (يعتمد على ALL_TAB_COLUMNS و CONSTRAINTS)
        // ملاحظة: استبدل :SchemaName باسم السكيما المطلوبة وقت التنفيذ (مثلاً AMRT)
        public const string OracleMetadataQuery = @"
            SELECT 
                cols.TABLE_NAME AS TableName,
                cols.COLUMN_NAME AS ColumnName,
                cols.DATA_TYPE AS DataType,
                CASE WHEN pk.COLUMN_NAME IS NOT NULL THEN 1 ELSE 0 END AS IsPrimaryKey,
                CASE WHEN fk.COLUMN_NAME IS NOT NULL THEN 1 ELSE 0 END AS IsForeignKey
            FROM ALL_TAB_COLUMNS cols
            JOIN ALL_TABLES tabs ON cols.TABLE_NAME = tabs.TABLE_NAME AND cols.OWNER = tabs.OWNER
            LEFT JOIN (SELECT cons.TABLE_NAME, cons_cols.COLUMN_NAME FROM ALL_CONSTRAINTS cons JOIN ALL_CONS_COLUMNS cons_cols ON cons.CONSTRAINT_NAME = cons_cols.CONSTRAINT_NAME WHERE cons.CONSTRAINT_TYPE = 'P') pk 
                ON cols.TABLE_NAME = pk.TABLE_NAME AND cols.COLUMN_NAME = pk.COLUMN_NAME
            LEFT JOIN (SELECT cons.TABLE_NAME, cons_cols.COLUMN_NAME FROM ALL_CONSTRAINTS cons JOIN ALL_CONS_COLUMNS cons_cols ON cons.CONSTRAINT_NAME = cons_cols.CONSTRAINT_NAME WHERE cons.CONSTRAINT_TYPE = 'R') fk 
                ON cols.TABLE_NAME = fk.TABLE_NAME AND cols.COLUMN_NAME = fk.COLUMN_NAME
            WHERE cols.OWNER = :SchemaName
            ORDER BY cols.TABLE_NAME, cols.COLUMN_ID;";
    }
}