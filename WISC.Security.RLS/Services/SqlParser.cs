using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WISC.Security.RLS
{
    /// <summary>
    /// SQL Parser - Extract metadata from any SQL string
    /// </summary>
    public class SqlParser : ISqlParser
    {
        public ParsedSqlResult Parse(string sql)
        {
            var result = new ParsedSqlResult
            {
                OriginalSql = sql,
                OperationType = DetectOperationType(sql)
            };

            result.Tables = ExtractTables(sql);
            result.Joins = ExtractJoins(sql);
            result.WhereClause = ExtractWhereClause(sql);
            result.HasSubqueries = HasComplexStructure(sql);
            result.HasCtes = sql.IndexOf("WITH ", StringComparison.OrdinalIgnoreCase) >= 0;

            return result;
        }

        public IReadOnlyList<string> ExtractTableNames(string sql)
        {
            var tables = ExtractTables(sql);
            return tables.Select(t => t.Name).Distinct().ToList();
        }

        public SqlOperationType DetectOperationType(string sql)
        {
            var upper = sql.Trim().ToUpperInvariant();
            
            if (upper.StartsWith("SELECT")) return SqlOperationType.Select;
            if (upper.StartsWith("INSERT")) return SqlOperationType.Insert;
            if (upper.StartsWith("UPDATE")) return SqlOperationType.Update;
            if (upper.StartsWith("DELETE")) return SqlOperationType.Delete;
            if (upper.StartsWith("MERGE")) return SqlOperationType.Merge;
            
            return SqlOperationType.Unknown;
        }

        public bool HasComplexStructure(string sql)
        {
            var upper = sql.ToUpperInvariant();
            return upper.Contains("(") && 
                   (upper.Contains("SELECT", StringComparison.OrdinalIgnoreCase) ||
                    upper.Contains("FROM", StringComparison.OrdinalIgnoreCase));
        }

        public string? ExtractWhereClause(string sql)
        {
            var upper = sql.ToUpperInvariant();
            var whereIndex = upper.IndexOf("WHERE", StringComparison.OrdinalIgnoreCase);
            
            if (whereIndex < 0) return null;

            // Find WHERE and extract until end or ORDER/GROUP/HAVING
            var start = whereIndex + 5; // "WHERE".Length
            var remaining = sql.Substring(start).Trim();

            var endMarkers = new[] { "ORDER BY", "GROUP BY", "HAVING" };
            var minEnd = remaining.Length;
            
            foreach (var marker in endMarkers)
            {
                var markerIndex = remaining.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (markerIndex >= 0 && markerIndex < minEnd)
                    minEnd = markerIndex;
            }

            return remaining.Substring(0, minEnd).Trim();
        }

        public IReadOnlyList<JoinClause> ExtractJoins(string sql)
        {
            var joins = new List<JoinClause>();
            
            // Pattern: JOIN table ON condition
            var joinPattern = @"\b(INNER|LEFT|RIGHT|FULL|OUTER|CROSS)?\s*JOIN\s+(\w+)(?:\s+(?:AS\s+)?(\w+))?\s+ON\s+([^\s]+\s*=\s*[^\s]+)";
            var matches = Regex.Matches(sql, joinPattern, RegexOptions.IgnoreCase);

            foreach (Match match in matches)
            {
                joins.Add(new JoinClause
                {
                    JoinType = match.Groups[1].Success ? match.Groups[1].Value.Trim() : "INNER",
                    TableName = match.Groups[2].Value,
                    Alias = match.Groups[3].Success ? match.Groups[3].Value : null,
                    Condition = match.Groups[4].Value
                });
            }

            return joins;
        }

        private List<TableReference> ExtractTables(string sql)
        {
            var tables = new List<TableReference>();
            var upper = sql.ToUpperInvariant();

            // Extract FROM clause tables
            var fromMatch = Regex.Match(sql, @"FROM\s+(\w+)(?:\s+(?:AS\s+)?(\w+))?", RegexOptions.IgnoreCase);
            if (fromMatch.Success)
            {
                tables.Add(new TableReference
                {
                    Name = fromMatch.Groups[1].Value,
                    Alias = fromMatch.Groups[2].Success ? fromMatch.Groups[2].Value : null,
                    Type = TableReferenceType.Main
                });
            }

            // Extract UPDATE table
            var updateMatch = Regex.Match(sql, @"UPDATE\s+(\w+)(?:\s+(?:AS\s+)?(\w+))?", RegexOptions.IgnoreCase);
            if (updateMatch.Success && !tables.Any(t => t.Name == updateMatch.Groups[1].Value))
            {
                tables.Add(new TableReference
                {
                    Name = updateMatch.Groups[1].Value,
                    Alias = updateMatch.Groups[2].Success ? updateMatch.Groups[2].Value : null,
                    Type = TableReferenceType.Main
                });
            }

            // Extract DELETE FROM table
            var deleteMatch = Regex.Match(sql, @"DELETE\s+FROM\s+(\w+)", RegexOptions.IgnoreCase);
            if (deleteMatch.Success && !tables.Any(t => t.Name == deleteMatch.Groups[1].Value))
            {
                tables.Add(new TableReference
                {
                    Name = deleteMatch.Groups[1].Value,
                    Type = TableReferenceType.Main
                });
            }

            // Extract INSERT INTO table
            var insertMatch = Regex.Match(sql, @"INSERT\s+INTO\s+(\w+)", RegexOptions.IgnoreCase);
            if (insertMatch.Success && !tables.Any(t => t.Name == insertMatch.Groups[1].Value))
            {
                tables.Add(new TableReference
                {
                    Name = insertMatch.Groups[1].Value,
                    Type = TableReferenceType.Main
                });
            }

            // Extract JOIN tables
            var joins = ExtractJoins(sql);
            foreach (var join in joins)
            {
                if (!tables.Any(t => t.Name == join.TableName))
                {
                    tables.Add(new TableReference
                    {
                        Name = join.TableName,
                        Alias = join.Alias,
                        Type = TableReferenceType.Join
                    });
                }
            }

            return tables;
        }
    }
}
