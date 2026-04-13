using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.LLM;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;
using Wisc.Mind.Application.Services;
using Wisc.Mind.Domain.Entities;

namespace Wisc.Mind.DynamicAgents.Rag
{
    /// <summary>
    /// Builds database-aware context prompts with dialect-specific rules and business rules injection
    /// Task 4.1: DatabaseTypeAware Prompt | Task 4.2: Business Rules Injection
    /// </summary>
    public class MetadataContextBuilder : IMetadataContextBuilder
    {
        private readonly ILogger<MetadataContextBuilder> _logger;

        public MetadataContextBuilder(ILogger<MetadataContextBuilder> logger)
        {
            _logger = logger;
        }

        public string BuildContext(IntentClassificationResult intent, HierarchicalSchema schema, string dbType)
        {
            _logger.LogInformation("Building context for intent: {Intent}, tables: {TableCount}, dbType: {DbType}",
                intent.PrimaryIntent, schema.Tables.Count, dbType);

            var sb = new System.Text.StringBuilder();

            // Task 4.1: Database Type and Dialect Instructions
            sb.AppendLine(GetDialectInstructions(dbType));
            sb.AppendLine();

            // Task 4.2: Business Rules for this intent type
            sb.AppendLine(GetBusinessRules(intent.PrimaryIntent));
            sb.AppendLine();

            // User intent and entities
            sb.AppendLine($"USER INTENT: {intent.PrimaryIntent}");
            if (intent.Entities?.Any() == true)
            {
                sb.AppendLine("EXTRACTED ENTITIES:");
                foreach (var entity in intent.Entities)
                {
                    sb.AppendLine($"  - {entity.Type}: {entity.Value} (original: {entity.OriginalText})");
                }
            }
            if (intent.MentionedColumns?.Any() == true)
            {
                sb.AppendLine($"MENTIONED COLUMNS: {string.Join(", ", intent.MentionedColumns)}");
            }
            sb.AppendLine();

            // Relevant tables with column details
            sb.AppendLine("=== DATABASE SCHEMA ===");
            sb.AppendLine();
            foreach (var table in schema.Tables)
            {
                sb.AppendLine($"TABLE: {table.TableName}");
                if (table.IsCore)
                    sb.AppendLine("  [CORE TABLE]");

                sb.AppendLine("  COLUMNS:");
                foreach (var col in table.Columns)
                {
                    var flags = new List<string>();
                    if (col.IsPrimaryKey) flags.Add("PK");
                    if (col.IsForeignKey) flags.Add("FK");
                    var flagsStr = flags.Any() ? $" [{string.Join(",", flags)}]" : "";
                    sb.AppendLine($"    - {col.ColumnName} ({col.DataType}){flagsStr}");
                }
                sb.AppendLine();
            }

            // Join guidance
            sb.AppendLine("=== JOIN GUIDANCE ===");
            sb.AppendLine("Use FK-PK relationships between tables for JOINs.");
            sb.AppendLine("Primary Keys are marked with [PK], Foreign Keys with [FK].");
            sb.AppendLine();

            // Generate SQL instruction
            sb.AppendLine("=== INSTRUCTION ===");
            sb.AppendLine($"Generate a {dbType} SQL query based on the user intent and schema above.");
            sb.AppendLine("The query should be syntactically correct for the specified database type.");
            sb.AppendLine();
            sb.AppendLine("=== CRITICAL RULES ===");
            sb.AppendLine("1. DO NOT guess column names. ONLY use column names listed in the COLUMNS section above.");
            sb.AppendLine("2. If you need a NAME/DESCRIPTION field (e.g., 'DMA Name') but the table only has an ID (e.g., 'DMA_ID'):");
            sb.AppendLine("   - Find another table in the schema that has BOTH the ID AND the Name column");
            sb.AppendLine("   - Use a JOIN to retrieve the name from that lookup table");
            sb.AppendLine("3. Example: If Table A has 'DMA_ID' but no 'DMA_NAME',");
            sb.AppendLine("   and Table B has both 'DMA_ID' AND 'DMA_NAME', then JOIN them.");
            sb.AppendLine("4. NEVER invent columns like 'DMA_NAME' if only 'DMA_ID' is listed in the schema.");
            sb.AppendLine("5. Only use columns explicitly shown in the COLUMNS list for each table.");

            var context = sb.ToString();
            _logger.LogDebug("Context built ({TokenCount} chars): {ContextPreview}...",
                context.Length, context.Substring(0, Math.Min(200, context.Length)));

            return context;
        }

        /// <summary>
        /// Task 4.2: Get business rules for the intent type
        /// Task 1: Now accepts external rules - kept for backward compatibility
        /// </summary>
        private string GetBusinessRules(string intentType)
        {
            // Task 1: No longer contains hardcoded rules - engine is domain-agnostic
            // Rules should be provided externally via the new BuildContext overloads
            return "=== BUSINESS RULES ===\nNo specific rules for this intent type.";
        }

        /// <summary>
        /// Format external business rules for LLM context (Task 1: Domain decoupling)
        /// </summary>
        private string FormatBusinessRules(IReadOnlyList<IntentBusinessRule> rules)
        {
            if (rules == null || rules.Count == 0)
            {
                return "=== BUSINESS RULES ===\nNo specific rules for this intent type.";
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== BUSINESS RULES ===");
            
            foreach (var rule in rules)
            {
                sb.AppendLine($"- {rule.RuleDescription}");
                
                if (!string.IsNullOrEmpty(rule.TableContext))
                {
                    sb.AppendLine($"  [Tables: {rule.TableContext}]");
                }
            }
            
            return sb.ToString();
        }

        /// <summary>
        /// Build context with externally provided business rules (Task 1: Domain decoupling)
        /// </summary>
        public string BuildContext(IntentClassificationResult intent, 
                                   HierarchicalSchema schema, 
                                   string dbType,
                                   IReadOnlyList<IntentBusinessRule> businessRules)
        {
            var formattedRules = FormatBusinessRules(businessRules);
            return BuildContextWithFormattedRules(intent, schema, dbType, formattedRules);
        }

        /// <summary>
        /// Build context with pre-formatted business rules text
        /// </summary>
        public string BuildContext(IntentClassificationResult intent,
                                   HierarchicalSchema schema,
                                   string dbType,
                                   string formattedRules)
        {
            return BuildContextWithFormattedRules(intent, schema, dbType, formattedRules);
        }

        /// <summary>
        /// Core context building with formatted rules injection
        /// </summary>
        private string BuildContextWithFormattedRules(IntentClassificationResult intent,
                                                      HierarchicalSchema schema,
                                                      string dbType,
                                                      string formattedRules)
        {
            _logger.LogInformation("Building context for intent: {Intent}, tables: {TableCount}, dbType: {DbType} (with external rules)",
                intent.PrimaryIntent, schema.Tables.Count, dbType);

            var sb = new System.Text.StringBuilder();

            // Task 4.1: Database Type and Dialect Instructions
            sb.AppendLine(GetDialectInstructions(dbType));
            sb.AppendLine();

            // Task 1: Business Rules from external provider (domain-agnostic)
            sb.AppendLine(formattedRules);
            sb.AppendLine();

            // User intent and entities
            sb.AppendLine($"USER INTENT: {intent.PrimaryIntent}");
            if (intent.Entities?.Any() == true)
            {
                sb.AppendLine("EXTRACTED ENTITIES:");
                foreach (var entity in intent.Entities)
                {
                    sb.AppendLine($"  - {entity.Type}: {entity.Value} (original: {entity.OriginalText})");
                }
            }
            if (intent.MentionedColumns?.Any() == true)
            {
                sb.AppendLine($"MENTIONED COLUMNS: {string.Join(", ", intent.MentionedColumns)}");
            }
            sb.AppendLine();

            // Relevant tables with column details
            sb.AppendLine("=== DATABASE SCHEMA ===");
            sb.AppendLine();
            foreach (var table in schema.Tables)
            {
                sb.AppendLine($"TABLE: {table.TableName}");
                if (table.IsCore)
                    sb.AppendLine("  [CORE TABLE]");

                sb.AppendLine("  COLUMNS:");
                foreach (var col in table.Columns)
                {
                    var flags = new List<string>();
                    if (col.IsPrimaryKey) flags.Add("PK");
                    if (col.IsForeignKey) flags.Add("FK");
                    var flagsStr = flags.Any() ? $" [{string.Join(",", flags)}]" : "";
                    sb.AppendLine($"    - {col.ColumnName} ({col.DataType}){flagsStr}");
                }
                sb.AppendLine();
            }

            // Join guidance
            sb.AppendLine("=== JOIN GUIDANCE ===");
            sb.AppendLine("Use FK-PK relationships between tables for JOINs.");
            sb.AppendLine("Primary Keys are marked with [PK], Foreign Keys with [FK].");
            sb.AppendLine();

            // Generate SQL instruction
            sb.AppendLine("=== INSTRUCTION ===");
            sb.AppendLine($"Generate a {dbType} SQL query based on the user intent and schema above.");
            sb.AppendLine("The query should be syntactically correct for the specified database type.");
            sb.AppendLine();
            sb.AppendLine("=== CRITICAL RULES ===");
            sb.AppendLine("1. DO NOT guess column names. ONLY use column names listed in the COLUMNS section above.");
            sb.AppendLine("2. If you need a NAME/DESCRIPTION field (e.g., 'DMA Name') but the table only has an ID (e.g., 'DMA_ID'):");
            sb.AppendLine("   - Find another table in the schema that has BOTH the ID AND the Name column");
            sb.AppendLine("   - Use a JOIN to retrieve the name from that lookup table");
            sb.AppendLine("3. Example: If Table A has 'DMA_ID' but no 'DMA_NAME',");
            sb.AppendLine("   and Table B has both 'DMA_ID' AND 'DMA_NAME', then JOIN them.");
            sb.AppendLine("4. NEVER invent columns like 'DMA_NAME' if only 'DMA_ID' is listed in the schema.");
            sb.AppendLine("5. Only use columns explicitly shown in the COLUMNS list for each table.");

            var context = sb.ToString();
            _logger.LogDebug("Context built ({TokenCount} chars): {ContextPreview}...",
                context.Length, context.Substring(0, Math.Min(200, context.Length)));

            return context;
        }

        /// <summary>
        /// Task 4.1: Get comprehensive dialect-specific instructions
        /// </summary>
        private string GetDialectInstructions(string dbType)
        {
            return dbType.ToUpper() switch
            {
                "SQLSERVER" => """
=== DATABASE DIALECT: SQL Server (T-SQL) ===

SYNTAX RULES:
1. LIMIT clauses: Use TOP n syntax
   Example: SELECT TOP 100 * FROM Table

2. Identifier quoting: Use square brackets []
   Example: [TableName].[ColumnName]
   Use when identifier is reserved word or contains spaces

3. Date/Time functions:
   - Current date/time: GETDATE()
   - Date addition: DATEADD(day, 1, DateColumn)
   - Date difference: DATEDIFF(day, StartDate, EndDate)
   - Format: FORMAT(DateColumn, 'yyyy-MM-dd')

4. String functions:
   - Concatenation: + operator or CONCAT()
   - Substring: SUBSTRING(string, start, length)
   - Length: LEN(string)

5. Aggregation: Standard SUM, COUNT, AVG, MIN, MAX

6. JOINs: Standard INNER JOIN, LEFT JOIN, RIGHT JOIN

7. CASE statements for conditional logic:
   CASE WHEN condition THEN value ELSE other END

8. NULL handling: ISNULL(column, default_value)
""",
                "ORACLE" => """
=== DATABASE DIALECT: Oracle (PL/SQL) ===

SYNTAX RULES:
1. LIMIT clauses: Use ROWNUM or FETCH FIRST
   Example: SELECT * FROM Table WHERE ROWNUM <= 100
   Or: SELECT * FROM Table FETCH FIRST 100 ROWS ONLY

2. Identifier quoting: Use double quotes ""
   Example: "TableName"."ColumnName"
   Oracle is case-sensitive when quoted

3. Date/Time functions:
   - Current date/time: SYSDATE
   - Date addition: SYSDATE + 1 (adds 1 day)
   - Truncate date: TRUNC(SYSDATE)
   - Format: TO_CHAR(DateColumn, 'YYYY-MM-DD')

4. String functions:
   - Concatenation: || operator or CONCAT()
   - Substring: SUBSTR(string, start, length)
   - Length: LENGTH(string)

5. Aggregation: Standard SUM, COUNT, AVG, MIN, MAX

6. JOINs: Standard INNER JOIN, LEFT JOIN, RIGHT JOIN
   Oracle also supports (+) syntax for outer joins (legacy)

7. CASE statements for conditional logic:
   CASE WHEN condition THEN value ELSE other END

8. NULL handling: NVL(column, default_value) or COALESCE()

9. Sequences for auto-increment: sequence_name.NEXTVAL
""",
                _ => """
=== DATABASE DIALECT: Generic SQL ===

Use standard ANSI SQL syntax where possible.
Avoid database-specific features.
"""
            };
        }
    }
}
