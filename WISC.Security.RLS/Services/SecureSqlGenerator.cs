using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WISC.Security.RLS
{
    /// <summary>
    /// Secure SQL Generator - Build SQL with automatic tenant filtering
    /// </summary>
    public class SecureSqlGenerator : ISecureSqlGenerator
    {
        public string BuildSelect(
            string tableName,
            IEnumerable<string>? columns,
            string? whereClause,
            string? tenantColumn,
            Guid? tenantId)
        {
            var colList = columns?.Any() == true 
                ? string.Join(", ", columns) 
                : "*";

            var sql = $"SELECT {colList} FROM {tableName}";

            // Add tenant filter first
            if (!string.IsNullOrEmpty(tenantColumn) && tenantId.HasValue)
            {
                sql += $" WHERE {tenantColumn} = '{tenantId}'";

                // Add user's WHERE clause with AND
                if (!string.IsNullOrEmpty(whereClause))
                {
                    sql += $" AND ({whereClause})";
                }
            }
            else if (!string.IsNullOrEmpty(whereClause))
            {
                sql += $" WHERE {whereClause}";
            }

            return sql;
        }

        public string BuildInsert(
            string tableName,
            Dictionary<string, object> values,
            string? tenantColumn,
            Guid? tenantId)
        {
            var allValues = new Dictionary<string, object>(values);

            // Add tenant if provided
            if (!string.IsNullOrEmpty(tenantColumn) && tenantId.HasValue)
            {
                allValues[tenantColumn] = tenantId.Value;
            }

            var columns = string.Join(", ", allValues.Keys);
            var valueList = string.Join(", ", allValues.Values.Select(FormatValue));

            return $"INSERT INTO {tableName} ({columns}) VALUES ({valueList})";
        }

        public string BuildUpdate(
            string tableName,
            Dictionary<string, object> setValues,
            string? whereClause,
            string? tenantColumn,
            Guid? tenantId)
        {
            var setClause = string.Join(", ", setValues.Select(kvp => $"{kvp.Key} = {FormatValue(kvp.Value)}"));

            var sql = $"UPDATE {tableName} SET {setClause}";

            // Add tenant filter first
            if (!string.IsNullOrEmpty(tenantColumn) && tenantId.HasValue)
            {
                sql += $" WHERE {tenantColumn} = '{tenantId}'";

                if (!string.IsNullOrEmpty(whereClause))
                {
                    sql += $" AND ({whereClause})";
                }
            }
            else if (!string.IsNullOrEmpty(whereClause))
            {
                sql += $" WHERE {whereClause}";
            }

            return sql;
        }

        public string BuildDelete(
            string tableName,
            string? whereClause,
            string? tenantColumn,
            Guid? tenantId)
        {
            var sql = $"DELETE FROM {tableName}";

            // Add tenant filter first
            if (!string.IsNullOrEmpty(tenantColumn) && tenantId.HasValue)
            {
                sql += $" WHERE {tenantColumn} = '{tenantId}'";

                if (!string.IsNullOrEmpty(whereClause))
                {
                    sql += $" AND ({whereClause})";
                }
            }
            else if (!string.IsNullOrEmpty(whereClause))
            {
                sql += $" WHERE {whereClause}";
            }

            return sql;
        }

        private string FormatValue(object value)
        {
            if (value == null)
                return "NULL";

            if (value is Guid guid)
                return $"'{guid}'";

            if (value is string str)
                return $"'{str.Replace("'", "''")}'";

            if (value is bool b)
                return b ? "1" : "0";

            if (value is DateTime dt)
                return $"'{dt:yyyy-MM-dd HH:mm:ss}'";

            return value.ToString() ?? "NULL";
        }
    }
}
