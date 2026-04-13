using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WISC.AI.Mind
{
    /// <summary>
    /// SQL Validator - Check generated SQL before execution
    /// </summary>
    public class SqlValidator : ISqlValidator
    {
        /// <summary>
        /// Validate SQL against schema
        /// </summary>
        public ValidationResult ValidateAgainstSchema(string sql, string rawSchemaJson)
        {
            var result = new ValidationResult();

            try
            {
                if (string.IsNullOrWhiteSpace(sql))
                {
                    result.IsValid = false;
                    result.Errors.Add("SQL is empty");
                    return result;
                }

                var upperSql = sql.ToUpperInvariant();

                // Check for valid SQL start
                var validStarts = new[] { "SELECT", "INSERT", "UPDATE", "DELETE", "WITH" };
                if (!validStarts.Any(s => upperSql.StartsWith(s)))
                {
                    result.Warnings.Add("SQL doesn't start with a standard command");
                }

                // Extract referenced tables
                var tables = ExtractTableReferences(sql);
                result.ReferencedTables = tables;

                // Check for SELECT without FROM (unless it's a simple value)
                if (upperSql.StartsWith("SELECT") && !upperSql.Contains("FROM") && !upperSql.Contains("GETDATE"))
                {
                    result.Errors.Add("SELECT statement missing FROM clause");
                }

                // Check for basic syntax issues
                var openParens = sql.Count(c => c == '(');
                var closeParens = sql.Count(c => c == ')');
                if (openParens != closeParens)
                {
                    result.Errors.Add($"Unbalanced parentheses: {openParens} open, {closeParens} close");
                }

                // Check for multiple statements (potential injection)
                var statements = sql.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                if (statements.Length > 1 && !string.IsNullOrWhiteSpace(statements[1]))
                {
                    result.Warnings.Add("Multiple SQL statements detected");
                }

                result.IsValid = !result.Errors.Any();
            }
            catch (Exception ex)
            {
                result.IsValid = false;
                result.Errors.Add($"Validation error: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// Check for SQL injection risks
        /// </summary>
        public SecurityCheckResult CheckSecurity(string sql)
        {
            var result = new SecurityCheckResult
            {
                IsSafe = true,
                DetectedRisks = new List<string>(),
                SanitizationApplied = new List<string>()
            };

            var upperSql = sql.ToUpperInvariant();

            // Check for dangerous patterns
            var dangerousPatterns = new Dictionary<string, string>
            {
                { @"--", "Comment injection" },
                { @"\/\*", "Block comment injection" },
                { @"EXEC\s*\(", "Dynamic execution" },
                { @"EXECUTE\s*\(", "Dynamic execution" },
                { @"sp_executesql", "Dynamic SQL" },
                { @";\s*DROP\s", "Drop command after statement" },
                { @";\s*DELETE\s", "Delete command after statement" },
                { @"UNION\s+SELECT", "Union injection" },
                { @"'\s*OR\s*'1'\s*=\s*'1", " tautology injection" },
            };

            foreach (var pattern in dangerousPatterns)
            {
                if (Regex.IsMatch(sql, pattern.Key, RegexOptions.IgnoreCase))
                {
                    result.DetectedRisks.Add(pattern.Value);
                    result.IsSafe = false;
                }
            }

            // Assess risk level
            if (result.DetectedRisks.Count == 0)
                result.RiskLevel = RiskLevel.None;
            else if (result.DetectedRisks.Count <= 2)
                result.RiskLevel = RiskLevel.Low;
            else if (result.DetectedRisks.Count <= 4)
                result.RiskLevel = RiskLevel.Medium;
            else
                result.RiskLevel = RiskLevel.High;

            return result;
        }

        /// <summary>
        /// Check for dangerous operations
        /// </summary>
        public DangerCheckResult CheckForDangers(string sql)
        {
            var result = new DangerCheckResult
            {
                DetectedRisks = new List<string>()
            };

            var upperSql = sql.ToUpperInvariant();

            // Check for DROP
            if (upperSql.Contains("DROP TABLE"))
            {
                result.DetectedRisks.Add("DROP TABLE operation detected");
                result.RequiresConfirmation = true;
            }

            if (upperSql.Contains("DROP DATABASE"))
            {
                result.DetectedRisks.Add("DROP DATABASE operation detected");
                result.RequiresConfirmation = true;
            }

            // Check for TRUNCATE
            if (upperSql.Contains("TRUNCATE"))
            {
                result.DetectedRisks.Add("TRUNCATE operation detected");
                result.RequiresConfirmation = true;
            }

            // Check for DELETE without WHERE
            if (upperSql.StartsWith("DELETE") && !upperSql.Contains("WHERE"))
            {
                result.DetectedRisks.Add("DELETE without WHERE clause");
                result.RequiresConfirmation = true;
            }

            // Check for UPDATE without WHERE
            if (upperSql.StartsWith("UPDATE") && !upperSql.Contains("WHERE"))
            {
                result.DetectedRisks.Add("UPDATE without WHERE clause");
                result.RequiresConfirmation = true;
            }

            // Check for SELECT * (performance warning)
            if (upperSql.Contains("SELECT *"))
            {
                result.DetectedRisks.Add("SELECT * may impact performance");
            }

            // Determine level
            if (result.DetectedRisks.Any(r => r.Contains("DROP") || r.Contains("TRUNCATE")))
                result.Level = RiskLevel.Critical;
            else if (result.DetectedRisks.Any(r => r.Contains("DELETE") || r.Contains("UPDATE")))
                result.Level = RiskLevel.High;
            else if (result.DetectedRisks.Any())
                result.Level = RiskLevel.Medium;
            else
                result.Level = RiskLevel.None;

            result.HasDangerousOperations = result.Level >= RiskLevel.High;

            return result;
        }

        /// <summary>
        /// Clean and sanitize SQL
        /// </summary>
        public string Sanitize(string sql)
        {
            if (string.IsNullOrWhiteSpace(sql))
                return sql;

            var sanitized = sql.Trim();

            // Remove markdown code blocks if present
            if (sanitized.StartsWith("```sql", StringComparison.OrdinalIgnoreCase))
                sanitized = sanitized.Substring(6).Trim();
            if (sanitized.StartsWith("```"))
                sanitized = sanitized.Substring(3).Trim();
            if (sanitized.EndsWith("```"))
                sanitized = sanitized.Substring(0, sanitized.Length - 3).Trim();

            // Remove trailing semicolon (optional, but consistent)
            sanitized = sanitized.TrimEnd(';', ' ');

            // Remove SQL keywords that might be in explanations
            var explanationPrefixes = new[] { "SQL:", "Query:", "Here is", "Here are" };
            foreach (var prefix in explanationPrefixes)
            {
                if (sanitized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    sanitized = sanitized.Substring(prefix.Length).Trim();
                }
            }

            return sanitized.Trim();
        }

        /// <summary>
        /// Suggest corrections for invalid SQL
        /// </summary>
        public string? SuggestCorrection(string sql, ValidationResult validation)
        {
            if (validation.IsValid)
                return null;

            var suggestions = new List<string>();

            foreach (var error in validation.Errors)
            {
                if (error.Contains("missing FROM"))
                {
                    suggestions.Add("Add a FROM clause to specify which table to query");
                }
                if (error.Contains("parentheses"))
                {
                    suggestions.Add("Check that all opening parentheses have matching closing parentheses");
                }
            }

            return suggestions.Any() ? string.Join("; ", suggestions) : null;
        }

        private List<TableReference> ExtractTableReferences(string sql)
        {
            var references = new List<TableReference>();
            var upperSql = sql.ToUpperInvariant();

            // Extract FROM table
            var fromMatch = Regex.Match(sql, @"FROM\s+(\w+)", RegexOptions.IgnoreCase);
            if (fromMatch.Success)
            {
                references.Add(new TableReference { TableName = fromMatch.Groups[1].Value });
            }

            // Extract JOIN tables
            var joinMatches = Regex.Matches(sql, @"JOIN\s+(\w+)", RegexOptions.IgnoreCase);
            foreach (Match match in joinMatches)
            {
                references.Add(new TableReference { TableName = match.Groups[1].Value });
            }

            // Extract INTO table (INSERT)
            var intoMatch = Regex.Match(sql, @"INTO\s+(\w+)", RegexOptions.IgnoreCase);
            if (intoMatch.Success && !references.Any(r => r.TableName == intoMatch.Groups[1].Value))
            {
                references.Add(new TableReference { TableName = intoMatch.Groups[1].Value });
            }

            // Extract UPDATE table
            var updateMatch = Regex.Match(sql, @"UPDATE\s+(\w+)", RegexOptions.IgnoreCase);
            if (updateMatch.Success && !references.Any(r => r.TableName == updateMatch.Groups[1].Value))
            {
                references.Add(new TableReference { TableName = updateMatch.Groups[1].Value });
            }

            return references;
        }
    }
}
