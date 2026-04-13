using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace WISC.AI.Mind
{
    /// <summary>
    /// Schema Formatter - Prepare JSON schema for AI consumption
    /// </summary>
    public class SchemaFormatter : ISchemaFormatter
    {
        /// <summary>
        /// Format JSON schema for LLM consumption
        /// </summary>
        public string FormatForLlm(string rawSchemaJson)
        {
            try
            {
                var schema = ParseSchema(rawSchemaJson);
                var sb = new StringBuilder();

                sb.AppendLine("Database Schema:");
                sb.AppendLine($"Type: {schema.Type}");
                sb.AppendLine();

                foreach (var table in schema.Tables)
                {
                    sb.AppendLine($"Table: {table.Name}");
                    if (!string.IsNullOrEmpty(table.Description))
                        sb.AppendLine($"  Description: {table.Description}");

                    sb.AppendLine("  Columns:");
                    foreach (var col in table.Columns)
                    {
                        var pkMarker = col.IsPrimaryKey ? " [PK]" : "";
                        var nullableMarker = col.IsNullable ? "" : " [NOT NULL]";
                        sb.AppendLine($"    - {col.Name}: {col.DataType}{pkMarker}{nullableMarker}");
                    }

                    if (table.PrimaryKeys.Any())
                    {
                        sb.AppendLine($"  Primary Keys: {string.Join(", ", table.PrimaryKeys)}");
                    }

                    sb.AppendLine();
                }

                // Add relationships if present
                if (schema.Relationships?.Any() == true)
                {
                    sb.AppendLine("Relationships:");
                    foreach (var rel in schema.Relationships)
                    {
                        sb.AppendLine($"  - {rel.FromTable}.{rel.FromColumn} → {rel.ToTable}.{rel.ToColumn} ({rel.Type})");
                    }
                }

                return sb.ToString();
            }
            catch
            {
                // If parsing fails, return as-is
                return rawSchemaJson;
            }
        }

        /// <summary>
        /// Format with minimal tokens
        /// </summary>
        public string FormatMinimal(string rawSchemaJson)
        {
            try
            {
                var schema = ParseSchema(rawSchemaJson);
                var sb = new StringBuilder();

                foreach (var table in schema.Tables)
                {
                    sb.Append($"{table.Name}(");
                    var cols = table.Columns.Select(c => c.Name);
                    sb.Append(string.Join(", ", cols));
                    sb.AppendLine(")");
                }

                return sb.ToString();
            }
            catch
            {
                return rawSchemaJson;
            }
        }

        /// <summary>
        /// Format with full details
        /// </summary>
        public string FormatComplete(string rawSchemaJson)
        {
            return FormatForLlm(rawSchemaJson);
        }

        /// <summary>
        /// Format specific tables only
        /// </summary>
        public string FormatSubset(string rawSchemaJson, IReadOnlyList<string> tableNames)
        {
            try
            {
                var schema = ParseSchema(rawSchemaJson);
                var subset = new DatabaseSchema
                {
                    DatabaseName = schema.DatabaseName,
                    Type = schema.Type,
                    Tables = schema.Tables.Where(t => tableNames.Contains(t.Name, StringComparer.OrdinalIgnoreCase)).ToList(),
                    Relationships = schema.Relationships?.Where(r => 
                        tableNames.Contains(r.FromTable, StringComparer.OrdinalIgnoreCase) ||
                        tableNames.Contains(r.ToTable, StringComparer.OrdinalIgnoreCase)).ToList()
                };

                return FormatForLlm(JsonSerializer.Serialize(subset));
            }
            catch
            {
                return rawSchemaJson;
            }
        }

        /// <summary>
        /// Detect database type from schema
        /// </summary>
        public DatabaseType DetectDatabaseType(string rawSchemaJson)
        {
            try
            {
 var schema = ParseSchema(rawSchemaJson);
                return schema.Type;
            }
            catch
            {
                // Try to detect from content
                var lower = rawSchemaJson.ToLowerInvariant();
                if (lower.Contains("postgresql") || lower.Contains("postgres"))
                    return DatabaseType.PostgreSql;
                if (lower.Contains("mysql"))
                    return DatabaseType.MySql;
                if (lower.Contains("oracle"))
                    return DatabaseType.Oracle;
                if (lower.Contains("sqlite"))
                    return DatabaseType.Sqlite;

                return DatabaseType.SqlServer;
            }
        }

        /// <summary>
        /// Validate schema format
        /// </summary>
        public SchemaValidationResult ValidateSchema(string rawSchemaJson)
        {
            var result = new SchemaValidationResult();

            try
            {
                if (string.IsNullOrWhiteSpace(rawSchemaJson))
                {
                    result.IsValid = false;
                    result.Errors.Add("Schema is empty");
                    return result;
                }

                var schema = ParseSchema(rawSchemaJson);

                if (schema.Tables == null || !schema.Tables.Any())
                {
                    result.IsValid = false;
                    result.Errors.Add("Schema contains no tables");
                    return result;
                }

                result.TableCount = schema.Tables.Count;
                result.ColumnCount = schema.Tables.Sum(t => t.Columns?.Count ?? 0);

                foreach (var table in schema.Tables)
                {
                    if (string.IsNullOrWhiteSpace(table.Name))
                    {
                        result.Errors.Add("Table with empty name found");
                    }

                    if (table.Columns == null || !table.Columns.Any())
                    {
                        result.Errors.Add($"Table '{table.Name}' has no columns");
                    }
                }

                result.IsValid = !result.Errors.Any();
            }
            catch (JsonException ex)
            {
                result.IsValid = false;
                result.Errors.Add($"Invalid JSON: {ex.Message}");
            }
            catch (Exception ex)
            {
                result.IsValid = false;
                result.Errors.Add($"Error validating schema: {ex.Message}");
            }

            return result;
        }

        private DatabaseSchema ParseSchema(string rawSchemaJson)
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            return JsonSerializer.Deserialize<DatabaseSchema>(rawSchemaJson, options) 
                ?? new DatabaseSchema();
        }
    }
}
