using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;
using Wisc.Mind.Application.Services;

using System.Text.RegularExpressions;

namespace Wisc.Mind.DynamicAgents.Rag
{
    public class ValidationEngine : IValidationEngine
    {
        private readonly ILogger<ValidationEngine> _logger;

        // READ-ONLY Enforcement: Forbidden keywords that modify data or schema
        private static readonly HashSet<string> ForbiddenKeywords = new(StringComparer.OrdinalIgnoreCase)
        {
            "INSERT", "UPDATE", "DELETE", "DROP", "TRUNCATE", "ALTER",
            "CREATE", "EXEC", "EXECUTE", "sp_", "xp_", "MERGE", "GRANT", "REVOKE"
        };

        // SQL Injection patterns (Task 2 enhancement)
        private static readonly string[] InjectionPatterns = new[]
        {
            @"--",                                          // Comment injection
            @"\/\*",                                        // Block comment start
            @"\*\/",                                        // Block comment end
            @";\s*(SELECT|INSERT|UPDATE|DELETE|DROP)",     // Stacked queries
            @"UNION\s+SELECT",                               // UNION injection
            @"'\s*OR\s*'1'\s*=\s*'1",                       // Classic OR 1=1
            @"\bOR\s+1\s*=\s*1\b",                          // Numeric OR 1=1
            @"EXEC\s*\(",                                  // EXEC injection
            @"sp_executesql",                               // Dynamic SQL
            @"0x[0-9a-f]+",                                // Hex encoded
            @"WAITFOR\s+DELAY",                             // Time-based blind
            @"BULK\s+INSERT",                              // Bulk operations
            @"INTO\s+OUTFILE",                              // File write
            @"LOAD_FILE",                                   // File read
            @"CHAR\s*\(",                                   // CHAR encoding
        };

        public ValidationEngine(ILogger<ValidationEngine> logger)
        {
            _logger = logger;
        }

        // Regex to strip markdown code blocks from SQL
        private static readonly Regex SqlMarkdownRegex = new Regex(
            @"```(?:sql)?\s*([\s\S]*?)\s*```",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public Task<ValidationResult> ValidateAsync(string sql, HierarchicalSchema schema, string dbType)
        {
            // Phase 1-A: Standard read-only validation (no action intent)
            return ValidateInternalAsync(sql, schema, dbType, isActionIntent: false, operationType: null);
        }

        // Phase 1-A: ActionIntent validation with DML safety checks
        public Task<ValidationResult> ValidateActionAsync(string sql, HierarchicalSchema schema, string dbType, string operationType)
        {
            // Phase 1-A: Action validation with DML safety checks enabled
            return ValidateInternalAsync(sql, schema, dbType, isActionIntent: true, operationType: operationType);
        }

        private Task<ValidationResult> ValidateInternalAsync(string sql, HierarchicalSchema schema, string dbType, bool isActionIntent, string? operationType)
        {
            var result = new ValidationResult { IsValid = true };

            // 🛡️ Strip markdown code blocks if present (Groq sometimes wraps SQL in backticks)
            sql = StripMarkdownFromSql(sql);

            // 🔥 NEW: Check if schema is empty - this indicates metadata fetch failed
            if (schema?.Tables == null || !schema.Tables.Any())
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    Message = "No schema metadata available. The system could not find any relevant tables for your query.",
                    Type = "MissingSchema",
                    Severity = "Error"
                });
                result.SuggestedFix = "Try rephrasing your query with more specific table names, or check if the database has table descriptions configured.";
                _logger.LogError("❌ Validation failed: Empty schema - no tables found for query");
                return Task.FromResult(result);
            }

            // 🔥 NEW: Check if SQL is empty or null
            if (string.IsNullOrWhiteSpace(sql))
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    Message = "No SQL generated. The LLM failed to produce a query.",
                    Type = "GenerationFailure",
                    Severity = "Error"
                });
                result.SuggestedFix = "Try rephrasing your query with clearer intent or check if the schema is properly loaded.";
                _logger.LogError("❌ Validation failed: Empty SQL from LLM");
                return Task.FromResult(result);
            }

            // Phase 1-A: DML Safety Validation for ActionIntents
            if (isActionIntent)
            {
                var dmlSafetyCheck = ValidateDmlSafety(sql, operationType);
                if (!dmlSafetyCheck.IsSafe)
                {
                    result.IsValid = false;
                    result.Errors.Add(new ValidationError
                    {
                        Message = $"DML SAFETY VIOLATION: {dmlSafetyCheck.Violation}",
                        Type = "SecurityRisk",
                        Severity = "Critical"
                    });
                    result.SuggestedFix = dmlSafetyCheck.SuggestedFix;
                    _logger.LogWarning("🚫 DML SAFETY violation: {Violation} | SQL: {SqlPreview}",
                        dmlSafetyCheck.Violation, sql.Substring(0, Math.Min(50, sql.Length)));
                    return Task.FromResult(result);
                }

                _logger.LogInformation("✅ DML Safety check passed for {OperationType}", operationType);
            }
            else
            {
                // 1. READ-ONLY Enforcement (Task 1) - REJECT non-SELECT operations
                var readOnlyCheck = IsReadOnlyQuery(sql);
                if (!readOnlyCheck.IsReadOnly)
                {
                    result.IsValid = false;
                    result.Errors.Add(new ValidationError
                    {
                        Message = $"READ-ONLY violation: {readOnlyCheck.Violation}. Only SELECT queries are allowed.",
                        Type = "SecurityRisk",
                        Severity = "Critical"
                    });
                    result.SuggestedFix = "Rewrite as a SELECT query or contact administrator";
                    _logger.LogWarning("🚫 READ-ONLY violation detected: {Violation} | SQL: {SqlPreview}",
                        readOnlyCheck.Violation, sql.Substring(0, Math.Min(50, sql.Length)));
                    return Task.FromResult(result);
                }
            }

            // 2. SQL Injection check (Task 2 - Enhanced)
            var injectionCheck = IsPotentialInjection(sql);
            if (injectionCheck.IsInjection)
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    Message = $"SQL Injection detected: {injectionCheck.Pattern}",
                    Type = "SecurityRisk",
                    Severity = "Critical",
                    LineNumber = 1
                });
                _logger.LogWarning("🚫 SQL Injection detected: {Pattern}", injectionCheck.Pattern);
                return Task.FromResult(result);
            }

            // 3. Basic syntax check (SELECT only)
            if (!IsValidSqlSyntax(sql))
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    Message = "Invalid SQL syntax - must start with SELECT",
                    Type = "Syntax"
                });
                result.SuggestedFix = "Ensure query starts with SELECT";
            }

            // 4. Schema validation - tables/columns exist?
            var extractedTables = ExtractTables(sql);
            var missingTables = new List<string>();
            foreach (var table in extractedTables)
            {
                if (!schema.Tables.Any(t => t.TableName.Equals(table, System.StringComparison.OrdinalIgnoreCase)))
                {
                    missingTables.Add(table);
                }
            }

            if (missingTables.Any())
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    Message = $"Unknown table(s) referenced in SQL: {string.Join(", ", missingTables)}. These tables are not in the fetched schema.",
                    Type = "UnknownTable",
                    Severity = "Error"
                });
                result.SuggestedFix = $"The query references tables that don't exist or weren't matched: {string.Join(", ", missingTables)}. Try using exact table names or checking table descriptions.";
                _logger.LogError("❌ Validation failed: Unknown tables: {Tables}", string.Join(", ", missingTables));
            }

            // 5. Column validation - columns must exist in schema?
            var (missingColumns, suggestedJoins) = ValidateColumns(sql, schema, extractedTables);
            if (missingColumns.Any())
            {
                result.IsValid = false;
                var columnList = string.Join(", ", missingColumns);
                var errorMsg = $"Unknown column(s) referenced in SQL: {columnList}. These columns do not exist in the provided schema.";
                
                // Add suggestions for JOINs if available
                if (suggestedJoins.Any())
                {
                    errorMsg += $" Suggested lookup tables: {string.Join(", ", suggestedJoins)}.";
                }
                
                result.Errors.Add(new ValidationError
                {
                    Message = errorMsg,
                    Type = "UnknownColumn",
                    Severity = "Error"
                });
                
                result.SuggestedFix = suggestedJoins.Any() 
                    ? $"The columns {columnList} don't exist. Use JOIN to get these from: {string.Join(", ", suggestedJoins)}"
                    : $"The columns {columnList} don't exist in any table. Use only columns listed in the schema.";
                    
                _logger.LogError("❌ Validation failed: Unknown columns: {Columns}. Suggested lookups: {Lookups}", 
                    columnList, string.Join(", ", suggestedJoins));
            }

            _logger.LogInformation("SQL validation: {IsValid}, Errors: {ErrorCount}, Warnings: {WarningCount}",
                result.IsValid, result.Errors.Count, result.Warnings.Count);

            return Task.FromResult(result);
        }

        /// <summary>
        /// READ-ONLY Enforcement: Validates that query is SELECT-only
        /// </summary>
        private (bool IsReadOnly, string? Violation) IsReadOnlyQuery(string sql)
        {
            // Normalize SQL for analysis
            var normalized = Regex.Replace(sql, @"\s+", " ", RegexOptions.IgnoreCase).Trim().ToUpper();
            
            // Must start with SELECT
            if (!normalized.StartsWith("SELECT"))
            {
                // Check what it starts with
                var firstWord = normalized.Split(' ', ';').FirstOrDefault() ?? "UNKNOWN";
                if (ForbiddenKeywords.Contains(firstWord))
                {
                    return (false, $"Query starts with forbidden keyword: {firstWord}");
                }
                return (false, "Query must start with SELECT");
            }

            // Check for forbidden keywords anywhere in the query
            var tokens = Regex.Split(normalized, @"[^A-Z0-9_]+");
            foreach (var token in tokens.Where(t => !string.IsNullOrWhiteSpace(t)))
            {
                if (ForbiddenKeywords.Contains(token))
                {
                    return (false, $"Forbidden keyword detected: {token}");
                }
            }

            // Additional pattern checks for hidden injections
            var dangerousPatterns = new[]
            {
                @";\s*INSERT", @";\s*UPDATE", @";\s*DELETE", @";\s*DROP", @";\s*EXEC",
                @"SELECT.*INTO\s+\w+",  // SELECT INTO (creates new table)
            };

            foreach (var pattern in dangerousPatterns)
            {
                if (Regex.IsMatch(sql, pattern, RegexOptions.IgnoreCase))
                {
                    return (false, $"Dangerous pattern detected: {pattern}");
                }
            }

            return (true, null);
        }

        /// <summary>
        /// Phase 1-A: DML Safety Validation for ActionIntents
        /// Validates UPDATE/DELETE have WHERE clause and rejects dangerous patterns
        /// </summary>
        private (bool IsSafe, string? Violation, string? SuggestedFix) ValidateDmlSafety(string sql, string? operationType)
        {
            var normalized = Regex.Replace(sql, @"\s+", " ", RegexOptions.IgnoreCase).Trim().ToUpper();

            // 1. NO WHERE, NO ACTION: UPDATE/DELETE must have WHERE clause
            if (normalized.StartsWith("UPDATE") || normalized.StartsWith("DELETE"))
            {
                // Check for WHERE clause
                var whereMatch = Regex.Match(normalized, @"\bWHERE\b", RegexOptions.IgnoreCase);
                if (!whereMatch.Success)
                {
                    return (false,
                        "UPDATE/DELETE without WHERE clause - BLOCKED to prevent mass data modification",
                        "Add a specific WHERE clause with primary key or unique identifier");
                }

                // 2. Check for dangerous WHERE patterns (1=1, TRUE, etc.)
                var dangerousWherePatterns = new[]
                {
                    @"WHERE\s+1\s*=\s*1",           // WHERE 1=1
                    @"WHERE\s+TRUE",                // WHERE TRUE (PostgreSQL)
                    @"WHERE\s+'\s*'\s*=\s*'\s*'",  // WHERE '' = ''
                };

                foreach (var pattern in dangerousWherePatterns)
                {
                    if (Regex.IsMatch(normalized, pattern, RegexOptions.IgnoreCase))
                    {
                        return (false,
                            "Dangerous WHERE pattern detected (always true condition)",
                            "Use specific column values in WHERE clause, not tautologies");
                    }
                }
            }

            // 3. Validate INSERT has column list (safer than implicit)
            if (normalized.StartsWith("INSERT"))
            {
                // Check if INSERT has explicit column list
                var hasColumnList = Regex.IsMatch(normalized, @"INSERT\s+INTO\s+\w+\s*\([^)]+\)", RegexOptions.IgnoreCase);
                if (!hasColumnList)
                {
                    return (false,
                        "INSERT without explicit column list - BLOCKED",
                        "Always specify column list: INSERT INTO Table (Col1, Col2) VALUES (...)");
                }
            }

            return (true, null, null);
        }

        /// <summary>
        /// SQL Injection Detection (Task 2 - Enhanced with Regex patterns)
        /// </summary>
        private (bool IsInjection, string? Pattern) IsPotentialInjection(string sql)
        {
            for (int i = 0; i < InjectionPatterns.Length; i++)
            {
                var pattern = InjectionPatterns[i];
                if (Regex.IsMatch(sql, pattern, RegexOptions.IgnoreCase))
                {
                    return (true, pattern);
                }
            }

            // Check for multiple statements (semicolons outside strings)
            var sqlWithoutStrings = Regex.Replace(sql, @"'[^']*'", "''");
            if (sqlWithoutStrings.Contains(';'))
            {
                return (true, "Multiple statements (; detected)");
            }

            return (false, null);
        }

        /// <summary>
        /// Basic SQL syntax validation - SELECT only for READ-ONLY mode
        /// </summary>
        private bool IsValidSqlSyntax(string sql)
        {
            var upper = sql.ToUpper().Trim();
            // READ-ONLY: Only SELECT is valid
            return upper.StartsWith("SELECT");
        }

        /// <summary>
        /// Smart Table Extraction with Alias Resolution
        /// Parses SQL to extract actual table names and resolve aliases (T1, T2, etc.) to real tables
        /// </summary>
        private List<string> ExtractTables(string sql)
        {
            var tables = new List<string>();
            var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            
            // Normalize SQL for parsing
            var normalizedSql = Regex.Replace(sql, @"\[|\]", " "); // Remove brackets
            var upperSql = normalizedSql.ToUpper();
            
            // Pattern 1: Parse FROM clause with optional alias
            // Matches: FROM TableName, FROM TableName T1, FROM TableName AS T1, FROM TableName T2
            var fromPattern = @"FROM\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?:AS\s+)?([A-Za-z_][A-Za-z0-9_]*)?";
            var fromMatches = Regex.Matches(normalizedSql, fromPattern, RegexOptions.IgnoreCase);
            foreach (Match match in fromMatches)
            {
                var tableName = match.Groups[1].Value.Trim();
                var alias = match.Groups[2].Value?.Trim();
                
                if (!string.IsNullOrEmpty(tableName) && !IsReservedWord(tableName))
                {
                    tables.Add(tableName);
                    if (!string.IsNullOrEmpty(alias) && !IsReservedWord(alias))
                    {
                        aliases[alias] = tableName;
                        _logger.LogDebug("Alias resolved: {Alias} -> {Table}", alias, tableName);
                    }
                }
            }
            
            // Pattern 2: Parse JOIN clauses with optional alias
            // Matches: JOIN TableName ON ..., JOIN TableName T1 ON ..., JOIN TableName AS T2 ON ...
            var joinPattern = @"JOIN\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?:AS\s+)?([A-Za-z_][A-Za-z0-9_]*)?";
            var joinMatches = Regex.Matches(normalizedSql, joinPattern, RegexOptions.IgnoreCase);
            foreach (Match match in joinMatches)
            {
                var tableName = match.Groups[1].Value.Trim();
                var alias = match.Groups[2].Value?.Trim();
                
                if (!string.IsNullOrEmpty(tableName) && !IsReservedWord(tableName))
                {
                    tables.Add(tableName);
                    if (!string.IsNullOrEmpty(alias) && !IsReservedWord(alias))
                    {
                        aliases[alias] = tableName;
                        _logger.LogDebug("Join alias resolved: {Alias} -> {Table}", alias, tableName);
                    }
                }
            }
            
            // Pattern 3: Handle comma-separated tables in FROM clause
            // e.g., FROM Table1 T1, Table2 T2, Table3
            var commaSeparatedPattern = @"FROM\s+([A-Za-z_][A-Za-z0-9_]*(?:\s+(?:AS\s+)?[A-Za-z_][A-Za-z0-9_]*)?(?:\s*,\s*[A-Za-z_][A-Za-z0-9_]*(?:\s+(?:AS\s+)?[A-Za-z_][A-Za-z0-9_]*)*)*)";
            var commaMatch = Regex.Match(normalizedSql, commaSeparatedPattern, RegexOptions.IgnoreCase);
            if (commaMatch.Success)
            {
                var fromSection = commaMatch.Groups[1].Value;
                // Split by comma to get individual tables
                var tableEntries = fromSection.Split(',');
                foreach (var entry in tableEntries)
                {
                    var parts = entry.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 0)
                    {
                        var tName = parts[0].Trim();
                        if (!IsReservedWord(tName) && !tables.Contains(tName, StringComparer.OrdinalIgnoreCase))
                        {
                            tables.Add(tName);
                        }
                        // Check for alias
                        if (parts.Length > 1 && !parts[1].Equals("AS", StringComparison.OrdinalIgnoreCase))
                        {
                            var al = parts[1].Trim();
                            if (!IsReservedWord(al))
                            {
                                aliases[al] = tName;
                            }
                        }
                        else if (parts.Length > 2 && parts[1].Equals("AS", StringComparison.OrdinalIgnoreCase))
                        {
                            var al = parts[2].Trim();
                            if (!IsReservedWord(al))
                            {
                                aliases[al] = tName;
                            }
                        }
                    }
                }
            }
            
            // Pattern 4: Extract table references from WHERE, SELECT, ORDER BY clauses that use aliases
            // This helps identify which aliases are actually table shortcuts
            var aliasUsagePattern = @"\b(T[0-9]+|[A-Z][0-9])\.[A-Za-z_]";
            var aliasMatches = Regex.Matches(normalizedSql, aliasUsagePattern, RegexOptions.IgnoreCase);
            foreach (Match match in aliasMatches)
            {
                var potentialAlias = match.Value.Substring(0, match.Value.Length - 2).Trim();
                if (!aliases.ContainsKey(potentialAlias))
                {
                    _logger.LogDebug("Detected potential alias usage: {Alias}", potentialAlias);
                }
            }
            
            _logger.LogInformation("Table extraction: Found {TableCount} tables, {AliasCount} aliases",
                tables.Distinct(StringComparer.OrdinalIgnoreCase).Count(), aliases.Count);
                
            if (aliases.Any())
            {
                _logger.LogDebug("Alias mappings: {Mappings}", 
                    string.Join(", ", aliases.Select(a => $"{a.Key}->{a.Value}")));
            }
            
            return tables.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        
        /// <summary>
        /// Check if a word is a SQL reserved word (not a table name)
        /// </summary>
        private bool IsReservedWord(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return true;
            
            var reservedWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SELECT", "FROM", "WHERE", "JOIN", "INNER", "OUTER", "LEFT", "RIGHT", "FULL", "CROSS",
                "ON", "AND", "OR", "NOT", "NULL", "IS", "IN", "EXISTS", "BETWEEN", "LIKE",
                "GROUP", "BY", "ORDER", "HAVING", "UNION", "ALL", "DISTINCT", "TOP", "LIMIT",
                "AS", "ASC", "DESC", "CASE", "WHEN", "THEN", "ELSE", "END", "IF", "WHILE",
                "INSERT", "UPDATE", "DELETE", "CREATE", "DROP", "ALTER", "TABLE", "VIEW",
                "VALUES", "INTO", "SET", "EXEC", "EXECUTE", "SP_EXECUTESQL"
            };
            
            return reservedWords.Contains(word);
        }

        /// <summary>
        /// Validates that all columns referenced in SQL exist in the schema.
        /// Returns missing columns and suggested lookup tables.
        /// </summary>
        private (List<string> MissingColumns, List<string> SuggestedLookupTables) ValidateColumns(string sql, HierarchicalSchema schema, List<string> extractedTables)
        {
            var missingColumns = new List<string>();
            var suggestedLookupTables = new List<string>();
            
            // Extract all potential column references from SQL
            var columnReferences = ExtractColumnReferences(sql);
            
            foreach (var colRef in columnReferences)
            {
                var tableName = colRef.TableName;
                var columnName = colRef.ColumnName;
                
                // If table is specified, check that table specifically
                if (!string.IsNullOrEmpty(tableName))
                {
                    var table = schema.Tables.FirstOrDefault(t => 
                        t.TableName.Equals(tableName, StringComparison.OrdinalIgnoreCase));
                    
                    if (table != null)
                    {
                        // Check if column exists in this table
                        var columnExists = table.Columns.Any(c => 
                            c.ColumnName.Equals(columnName, StringComparison.OrdinalIgnoreCase));
                        
                        if (!columnExists)
                        {
                            missingColumns.Add($"{tableName}.{columnName}");
                            
                            // Look for this column in other tables (potential lookup tables)
                            var otherTablesWithColumn = schema.Tables
                                .Where(t => !t.TableName.Equals(tableName, StringComparison.OrdinalIgnoreCase))
                                .Where(t => t.Columns.Any(c => 
                                    c.ColumnName.Equals(columnName, StringComparison.OrdinalIgnoreCase)))
                                .Select(t => t.TableName)
                                .ToList();
                            
                            suggestedLookupTables.AddRange(otherTablesWithColumn);
                        }
                    }
                }
                else
                {
                    // No table qualifier - check all tables in schema
                    var columnExists = schema.Tables.Any(t => 
                        t.Columns.Any(c => c.ColumnName.Equals(columnName, StringComparison.OrdinalIgnoreCase)));
                    
                    if (!columnExists)
                    {
                        missingColumns.Add(columnName);
                        
                        // Suggest tables with similar column names (e.g., DMA_ID exists somewhere)
                        var similarColumns = schema.Tables
                            .Where(t => t.Columns.Any(c => 
                                c.ColumnName.Contains(columnName.Replace("NAME", "ID"), StringComparison.OrdinalIgnoreCase) ||
                                c.ColumnName.Replace("NAME", "ID").Contains(columnName, StringComparison.OrdinalIgnoreCase)))
                            .Select(t => t.TableName)
                            .ToList();
                        
                        suggestedLookupTables.AddRange(similarColumns);
                    }
                }
            }
            
            return (missingColumns.Distinct().ToList(), suggestedLookupTables.Distinct().ToList());
        }

        /// <summary>
        /// Extracts column references from SQL (both qualified Table.Column and unqualified Column)
        /// CRITICAL: Ignores AS aliases (e.g., "column AS alias", COUNT(*) AS "عدد العدادات")
        /// </summary>
        private List<(string TableName, string ColumnName)> ExtractColumnReferences(string sql)
        {
            var references = new List<(string TableName, string ColumnName)>();
            var normalizedSql = Regex.Replace(sql, @"\[|\]", " "); // Remove brackets
            
            // Pattern 1: Qualified column references (Table.Column)
            // Match patterns like "T1.DMA_NAME", "STAT_DMA.DMA_NAME", etc.
            // BUT: Skip patterns that look like Table.Alias (where Alias is after AS)
            var qualifiedPattern = @"\b([A-Za-z_][A-Za-z0-9_]*)\.([A-Za-z_][A-Za-z0-9_]*)\b";
            var qualifiedMatches = Regex.Matches(normalizedSql, qualifiedPattern);
            foreach (Match match in qualifiedMatches)
            {
                var tableName = match.Groups[1].Value;
                var columnName = match.Groups[2].Value;
                
                // Skip if it's a reserved word or the text after it is an alias
                if (!IsReservedWord(columnName) && !IsReservedWord(tableName) && !IsLikelyAlias(normalizedSql, match.Index, columnName))
                {
                    references.Add((tableName, columnName));
                }
            }
            
            // Pattern 2: Extract SELECT clause and strip all aliases BEFORE parsing
            var selectMatch = Regex.Match(normalizedSql, @"SELECT\s+(.*?)\s+FROM\b", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (selectMatch.Success)
            {
                var selectClause = selectMatch.Groups[1].Value;
                
                // 🛡️ STRIP ALL ALIASES FIRST
                // Remove: AS "alias", AS alias, AS [alias], and implicit aliases
                selectClause = StripAllAliases(selectClause);
                
                // Now split by comma and process remaining column expressions
                var columns = selectClause.Split(',');
                foreach (var col in columns)
                {
                    var cleanCol = col.Trim();
                    if (string.IsNullOrWhiteSpace(cleanCol))
                        continue;
                    
                    // Remove function calls (e.g., "COUNT(*)", "SUM(amount)")
                    cleanCol = Regex.Replace(cleanCol, @"[A-Za-z_][A-Za-z0-9_]*\s*\([^)]*\)", "");
                    cleanCol = cleanCol.Trim();
                    
                    // Skip wildcards, empty, and reserved words
                    if (cleanCol == "*" || string.IsNullOrWhiteSpace(cleanCol) || IsReservedWord(cleanCol))
                        continue;
                    
                    // Extract qualified reference (Table.Column) if present
                    var qualifiedRef = Regex.Match(cleanCol, @"^([A-Za-z_][A-Za-z0-9_]*)\.([A-Za-z_][A-Za-z0-9_]*)$");
                    if (qualifiedRef.Success)
                    {
                        var tableName = qualifiedRef.Groups[1].Value;
                        var columnName = qualifiedRef.Groups[2].Value;
                        if (!IsReservedWord(columnName) && !IsReservedWord(tableName))
                        {
                            references.Add((tableName, columnName));
                        }
                    }
                    // Extract unqualified column name
                    else if (!cleanCol.Contains(".") && !cleanCol.Contains(" "))
                    {
                        if (!IsReservedWord(cleanCol))
                        {
                            references.Add(("", cleanCol));
                        }
                    }
                }
            }
            
            // Pattern 3: WHERE clause columns (no aliases in WHERE)
            var whereMatch = Regex.Match(normalizedSql, @"WHERE\s+(.*?)(?:\s+ORDER\s+BY|\s+GROUP\s+BY|\s+HAVING|$)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (whereMatch.Success)
            {
                var whereClause = whereMatch.Groups[1].Value;
                // Extract qualified references first (Table.Column)
                var whereQualified = Regex.Matches(whereClause, @"\b([A-Za-z_][A-Za-z0-9_]*)\.([A-Za-z_][A-Za-z0-9_]*)\b");
                foreach (Match match in whereQualified)
                {
                    var tableName = match.Groups[1].Value;
                    var columnName = match.Groups[2].Value;
                    if (!IsReservedWord(columnName) && !IsReservedWord(tableName))
                    {
                        references.Add((tableName, columnName));
                    }
                }
                
                // Extract unqualified identifiers
                var identifiers = Regex.Matches(whereClause, @"\b([A-Za-z_][A-Za-z0-9_]*)\b");
                foreach (Match match in identifiers)
                {
                    var identifier = match.Groups[1].Value;
                    if (!IsReservedWord(identifier) && !IsLiteralValue(identifier))
                    {
                        // Skip if already captured as qualified reference
                        if (!references.Any(r => r.ColumnName.Equals(identifier, StringComparison.OrdinalIgnoreCase)))
                        {
                            references.Add(("", identifier));
                        }
                    }
                }
            }
            
            // Pattern 4: GROUP BY and ORDER BY columns (no aliases here either)
            var groupByMatch = Regex.Match(normalizedSql, @"GROUP\s+BY\s+(.*?)(?:\s+ORDER\s+BY|\s+HAVING|$)", RegexOptions.IgnoreCase);
            if (groupByMatch.Success)
            {
                var groupCols = groupByMatch.Groups[1].Value.Split(',');
                foreach (var col in groupCols)
                {
                    var cleanCol = col.Trim();
                    var qualifiedRef = Regex.Match(cleanCol, @"^([A-Za-z_][A-Za-z0-9_]*)\.([A-Za-z_][A-Za-z0-9_]*)$");
                    if (qualifiedRef.Success)
                    {
                        references.Add((qualifiedRef.Groups[1].Value, qualifiedRef.Groups[2].Value));
                    }
                    else if (!IsReservedWord(cleanCol) && !string.IsNullOrWhiteSpace(cleanCol))
                    {
                        references.Add(("", cleanCol));
                    }
                }
            }
            
            return references.Distinct().ToList();
        }

        /// <summary>
        /// Strip all AS aliases from a SELECT clause expression
        /// Handles: AS "alias", AS alias, AS [alias], and implicit aliases (column alias without AS)
        /// </summary>
        private string StripAllAliases(string selectClause)
        {
            if (string.IsNullOrWhiteSpace(selectClause))
                return selectClause;
            
            // Pattern 1: Explicit AS with double quotes (e.g., AS "عدد العدادات")
            // Pattern 2: Explicit AS with single quotes (e.g., AS 'alias')
            // Pattern 3: Explicit AS with brackets (e.g., AS [alias])
            // Pattern 4: Explicit AS with unquoted identifier (e.g., AS alias)
            selectClause = Regex.Replace(selectClause, 
                @"\s+AS\s+""[^""]*""", "", RegexOptions.IgnoreCase);
            selectClause = Regex.Replace(selectClause, 
                @"\s+AS\s+'[^']*'", "", RegexOptions.IgnoreCase);
            selectClause = Regex.Replace(selectClause, 
                @"\s+AS\s+\[[^\]]*\]", "", RegexOptions.IgnoreCase);
            selectClause = Regex.Replace(selectClause, 
                @"\s+AS\s+[A-Za-z_][A-Za-z0-9_]*", "", RegexOptions.IgnoreCase);
            
            // Pattern 5: Implicit aliases (expression followed by identifier without AS)
            // For complex expressions, we need to be careful - only remove obvious aliases
            // This handles: "COUNT(*) cnt", "column_name alias" at end of expression
            selectClause = Regex.Replace(selectClause,
                @"(?<=[\*\)0-9])\s+([A-Za-z_][A-Za-z0-9_]*)\s*(,|$)", " $2", RegexOptions.IgnoreCase);
            
            return selectClause;
        }

        /// <summary>
        /// Check if a column reference is likely an alias (follows AS keyword)
        /// </summary>
        private bool IsLikelyAlias(string sql, int matchIndex, string columnName)
        {
            // Look at the text after this match to see if it follows AS
            var textAfter = sql.Substring(Math.Min(matchIndex + columnName.Length, sql.Length));
            
            // Check if preceded by AS
            var textBefore = sql.Substring(0, Math.Max(0, matchIndex));
            var lastAsIndex = textBefore.LastIndexOf("AS", StringComparison.OrdinalIgnoreCase);
            if (lastAsIndex >= 0)
            {
                var betweenText = textBefore.Substring(lastAsIndex + 2).Trim();
                // If there's nothing but whitespace and punctuation between AS and this identifier,
                // it's likely an alias
                if (string.IsNullOrWhiteSpace(betweenText) || betweenText.Length < 3)
                {
                    return true;
                }
            }
            
            return false;
        }

        /// <summary>
        /// Check if a value looks like a literal (number, quoted string)
        /// </summary>
        private bool IsLiteralValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            
            // Check for quoted strings
            if (value.StartsWith("'") && value.EndsWith("'")) return true;
            if (value.StartsWith("\"") && value.EndsWith("\"")) return true;
            
            // Check for numbers
            if (decimal.TryParse(value, out _)) return true;
            
            // Check for date literals
            if (value.Contains("-") && value.Any(char.IsDigit)) return true;
            
            return false;
        }

        /// <summary>
        /// Strips markdown code block markers from SQL (e.g., ```sql ... ```)
        /// </summary>
        private string StripMarkdownFromSql(string sql)
        {
            if (string.IsNullOrWhiteSpace(sql))
                return sql;

            // Check if wrapped in markdown code blocks
            var match = SqlMarkdownRegex.Match(sql);
            if (match.Success)
            {
                var cleaned = match.Groups[1].Value.Trim();
                _logger.LogDebug("Stripped markdown from SQL. Original length: {Original}, Cleaned length: {Cleaned}",
                    sql.Length, cleaned.Length);
                return cleaned;
            }

            // Also clean up stray backticks
            return sql.Replace("`", "").Trim();
        }
    }
}
