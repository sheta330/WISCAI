using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WISC.Security.RLS
{
    /// <summary>
    /// Tenant Injector - Manual RLS injection into SQL
    /// </summary>
    public class TenantInjector : ITenantInjector
    {
        public string InjectIntoTable(string sql, string tableName, string tenantColumn, Guid tenantId)
        {
            var tables = new[] { tableName };
            return InjectIntoTables(sql, tables, tenantColumn, tenantId);
        }

        public string InjectIntoTables(string sql, IEnumerable<string> tableNames, string tenantColumn, Guid tenantId)
        {
            var upperSql = sql.ToUpperInvariant();
            var result = sql;

            foreach (var tableName in tableNames)
            {
                result = InjectForTable(result, tableName, tenantColumn, tenantId);
            }

            return result;
        }

        public string InjectIntoAllTables(string sql, string tenantColumn, Guid tenantId)
        {
            var parser = new SqlParser();
            var tableNames = parser.ExtractTableNames(sql);
            return InjectIntoTables(sql, tableNames, tenantColumn, tenantId);
        }

        public string InjectWithPredicate(string sql, Func<string, bool> shouldInject, string tenantColumn, Guid tenantId)
        {
            var parser = new SqlParser();
            var tables = parser.ExtractTableNames(sql);
            var tablesToInject = tables.Where(shouldInject);
            
            return InjectIntoTables(sql, tablesToInject, tenantColumn, tenantId);
        }

        public bool HasExistingTenantFilter(string sql, string tenantColumn, Guid tenantId)
        {
            var tenantGuid = tenantId.ToString();
            var patterns = new[]
            {
                $"{tenantColumn}\\s*=\\s*'{tenantGuid}'",
                $"{tenantColumn}\\s*=\\s*'{tenantGuid.ToUpperInvariant()}'",
                $"{tenantColumn}\\s*=\\s*'{tenantGuid.ToLowerInvariant()}'",
                $"{tenantColumn}\\s*=\\s*@TenantId",
                $"\"{tenantColumn}\"\\s*=\\s*'{tenantGuid}'",
                $"\\[{tenantColumn}\\]\\s*=\\s*'{tenantGuid}'"
            };

            return patterns.Any(pattern => Regex.IsMatch(sql, pattern, RegexOptions.IgnoreCase));
        }

        private string InjectForTable(string sql, string tableName, string tenantColumn, Guid tenantId)
        {
            var upperSql = sql.ToUpperInvariant();
            var upperTable = tableName.ToUpperInvariant();

            // Check if table exists in SQL
            if (!upperSql.Contains(upperTable))
                return sql;

            // Check if already has tenant filter for this table
            if (HasTenantFilterForTable(sql, tableName, tenantColumn, tenantId))
                return sql;

            var tenantValue = $"'{tenantId}'";
            var filter = $"{tenantColumn} = {tenantValue}";

            // Determine SQL type and inject appropriately
            if (upperSql.StartsWith("SELECT"))
            {
                return InjectIntoSelect(sql, tableName, filter);
            }
            else if (upperSql.StartsWith("UPDATE"))
            {
                return InjectIntoUpdate(sql, tableName, filter);
            }
            else if (upperSql.StartsWith("DELETE"))
            {
                return InjectIntoDelete(sql, tableName, filter);
            }
            else if (upperSql.StartsWith("INSERT"))
            {
                return InjectIntoInsert(sql, tableName, tenantColumn, tenantValue);
            }

            return sql;
        }

        private string InjectIntoSelect(string sql, string tableName, string filter)
        {
            var upperSql = sql.ToUpperInvariant();
            
            // Check if already has WHERE
            var hasWhere = upperSql.Contains(" WHERE ");
            
            if (hasWhere)
            {
                // Inject before existing WHERE conditions
                // Find the position of WHERE
                var whereIndex = upperSql.IndexOf(" WHERE ");
                var beforeWhere = sql.Substring(0, whereIndex + 7);
                var afterWhere = sql.Substring(whereIndex + 7);
                
                // Check if we need to inject this specific table's filter
                // For now, inject at the beginning of WHERE with AND
                return $"{beforeWhere}{filter} AND {afterWhere}";
            }
            else
            {
                // Add WHERE clause before ORDER BY, GROUP BY, or end
                var endMarkers = new[] { " ORDER BY ", " GROUP BY ", " HAVING " };
                var minPos = sql.Length;
                var foundMarker = "";

                foreach (var marker in endMarkers)
                {
                    var pos = upperSql.IndexOf(marker);
                    if (pos >= 0 && pos < minPos)
                    {
                        minPos = pos;
                        foundMarker = marker;
                    }
                }

                if (minPos < sql.Length)
                {
                    return sql.Substring(0, minPos) + $" WHERE {filter}" + foundMarker.ToUpperInvariant() + sql.Substring(minPos + foundMarker.Length).TrimStart();
                }
                else
                {
                    return sql + $" WHERE {filter}";
                }
            }
        }

        private string InjectIntoUpdate(string sql, string tableName, string filter)
        {
            var upperSql = sql.ToUpperInvariant();
            var hasWhere = upperSql.Contains(" WHERE ");

            if (hasWhere)
            {
                var whereIndex = upperSql.IndexOf(" WHERE ");
                var beforeWhere = sql.Substring(0, whereIndex + 7);
                var afterWhere = sql.Substring(whereIndex + 7);
                return $"{beforeWhere}{filter} AND {afterWhere}";
            }
            else
            {
                return $"{sql} WHERE {filter}";
            }
        }

        private string InjectIntoDelete(string sql, string tableName, string filter)
        {
            var upperSql = sql.ToUpperInvariant();
            var hasWhere = upperSql.Contains(" WHERE ");

            if (hasWhere)
            {
                var whereIndex = upperSql.IndexOf(" WHERE ");
                var beforeWhere = sql.Substring(0, whereIndex + 7);
                var afterWhere = sql.Substring(whereIndex + 7);
                return $"{beforeWhere}{filter} AND {afterWhere}";
            }
            else
            {
                return $"{sql} WHERE {filter}";
            }
        }

        private string InjectIntoInsert(string sql, string tableName, string tenantColumn, string tenantValue)
        {
            // For INSERT, we need to add the tenant column to the column list and values
            var upperSql = sql.ToUpperInvariant();
            
            // Check if VALUES or SELECT
            var hasValues = upperSql.Contains(" VALUES ");
            
            if (hasValues)
            {
                // Insert into column list
                var valuesIndex = upperSql.IndexOf(" VALUES ");
                var beforeValues = sql.Substring(0, valuesIndex);
                var afterValuesStart = sql.Substring(valuesIndex);

                // Find the column list (between table name and VALUES)
                var columnsMatch = Regex.Match(beforeValues, @$"INSERT\s+INTO\s+\w+\s*\(([^)]+)");
                if (columnsMatch.Success)
                {
                    var beforeColumns = beforeValues.Substring(0, columnsMatch.Groups[1].Index - 1);
                    var columns = columnsMatch.Groups[1].Value;
                    var afterColumns = beforeValues.Substring(columnsMatch.Groups[1].Index + columnsMatch.Groups[1].Length);

                    // Add tenant column
                    var newColumns = $"{columns}, {tenantColumn}";

                    // Now find and modify the values
                    var valuesMatch = Regex.Match(afterValuesStart, @"VALUES\s*\(([^)]+)");
                    if (valuesMatch.Success)
                    {
                        var values = valuesMatch.Groups[1].Value;
                        var newValues = $"{values}, {tenantValue}";

                        return $"{beforeColumns}({newColumns}{afterColumns}VALUES ({newValues}{afterValuesStart.Substring(valuesMatch.Index + valuesMatch.Length)}";
                    }
                }
            }

            return sql;
        }

        private bool HasTenantFilterForTable(string sql, string tableName, string tenantColumn, Guid tenantId)
        {
            // Check if there's already a tenant filter specifically for this table
            // This is a simplified check - in production, you'd need more sophisticated parsing
            var patterns = new[]
            {
                $"{tableName}.{tenantColumn}",
                $"{tableName}\.{tenantColumn}",
                $"\\[{tableName}\\].{tenantColumn}",
                $"\"{tableName}\".{tenantColumn}"
            };

            return patterns.Any(pattern => Regex.IsMatch(sql, pattern, RegexOptions.IgnoreCase)) &&
                   HasExistingTenantFilter(sql, tenantColumn, tenantId);
        }
    }
}
