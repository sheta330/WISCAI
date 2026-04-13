using Microsoft.Extensions.Logging;
using System.Text.Json;
using System.Text.RegularExpressions;
using Wisc.Mind.DynamicAgents.LLM;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;
using Wisc.Mind.Application.Interfaces; // ILLMClient

namespace Wisc.Mind.DynamicAgents.Rag
{
    public class CommandGenerator : ICommandGenerator
    {
        private readonly ILLMClient _llmClient;
        private readonly ILogger<CommandGenerator> _logger;

        // Regex for robust JSON extraction from LLM responses
        private static readonly Regex JsonBlockRegex = new Regex(
            @"```json\s*([\s\S]*?)\s*```",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex JsonObjectRegex = new Regex(
            @"\{[\s\S]*?""sql""[\s\S]*?\}",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public CommandGenerator(ILLMClient llmClient, ILogger<CommandGenerator> logger)
        {
            _llmClient = llmClient;
            _logger = logger;
        }

        public async Task<CommandResult> GenerateAsync(string contextPrompt, string userSpeech, string dbType)
        {
            var prompt = $"Based on the following database schema and user request, generate valid SQL query.\n\n" +
                $"{contextPrompt}\n\n" +
                $"=== CRITICAL RULES ===\n" +
                $"1. DO NOT guess column names. ONLY use column names explicitly listed in the schema above.\n" +
                $"2. If you need a name/description field (e.g., 'DMA Name') and the primary table only has an ID (e.g., 'DMA_ID'),\n" +
                $"   you MUST find the related lookup table in the provided schema and use a JOIN to get the name.\n" +
                $"3. Example: If Table A has 'DMA_ID' but not 'DMA_NAME', and Table B has both 'DMA_ID' and 'DMA_NAME',\n" +
                $"   you MUST JOIN Table A to Table B to get DMA_NAME.\n" +
                $"4. NEVER invent columns like 'DMA_NAME' if only 'DMA_ID' exists in the schema.\n" +
                $"5. If a required column does not exist in any table, use the ID column and note this in the explanation.\n\n" +
                $"User Request: {userSpeech}\n\n" +
                $"Generate ONLY valid SQL. Include explanation. Format as JSON:\n" +
                "{\n" +
                "  \"sql\": \"\",\n" +
                "  \"explanation\": \"\",\n" +
                "  \"parameters\": [],\n" +
                "  \"is_complex_query\": true/false\n" +
                "}";

            _logger.LogInformation("Generating SQL for: {UserSpeech}", userSpeech);

            // Phase 2-B: Enhanced System Prompt with MANDATORY DML SAFETY + MULTI-STEP FORMAT
            var systemPrompt = @"You are an AI SQL Generator with STRICT SAFETY PROTOCOLS.

=== MANDATORY DML RULES (VIOLATION = REJECTION) ===
1. NO WHERE, NO ACTION: Any UPDATE or DELETE WITHOUT a specific WHERE clause is FORBIDDEN.
2. NULL VIOLATION: You MUST include ALL columns flagged with [NN] (Not Null) in every INSERT statement.
3. DRAFT ONLY: All DML statements (INSERT/UPDATE/DELETE) MUST be marked as [DRAFT_ACTION] for user confirmation.
4. NO WILDCARD UPDATES: UPDATE without WHERE clause containing specific column values is BLOCKED.
5. CHECK CONSTRAINTS: If a column has [CHK] flag, values MUST satisfy the constraint condition.

=== CONSTRAINT FLAG LEGEND ===
[PK] = Primary Key - Required for UPDATE/DELETE WHERE clauses
[FK] = Foreign Key - Must reference valid existing rows
[NN] = NOT NULL - MUST be included in INSERT statements
[DEF] = Has Default Value - Can omit in INSERT if not [NN]
[CHK] = Check Constraint - Value must satisfy condition

=== MULTI-STEP OPERATION FORMAT (Phase 2-B) ===
For complex business operations requiring multiple DML statements:
1. Use the 'steps' array to define sequential operations
2. Each step must have: step_number, description, sql, depends_on (optional)
3. Dependencies ensure proper execution order (e.g., Step 2 depends on Step 1 completing)
4. Example: Create Order → Deduct Inventory → Update Customer Balance

JSON FORMAT FOR MULTI-STEP:
{
  ""is_multi_step"": true,
  ""operation_name"": ""Create Order with Inventory Update"",
  ""steps"": [
    {""step_number"": 1, ""description"": ""Insert Order"", ""sql"": ""INSERT INTO Orders...""},
    {""step_number"": 2, ""description"": ""Deduct Inventory"", ""sql"": ""UPDATE Inventory..."", ""depends_on"": [1]},
    {""step_number"": 3, ""description"": ""Update Customer"", ""sql"": ""UPDATE Customers..."", ""depends_on"": [1]}
  ],
  ""is_complex_query"": true
}

SAFETY FIRST: When in doubt, ask for confirmation rather than risk data corruption.
All multi-step operations execute atomically - if one step fails, ALL steps rollback.";

            var llmRequest = new LLMChatRequest
            {
                SystemPrompt = systemPrompt,
                UserPrompt = prompt,
                Temperature = 0.1,
                MaxTokens = 1000
            };
            var llmResponse = await _llmClient.SendAsync(llmRequest);
            var response = llmResponse.Content;

            // Parse JSON response with robust extraction
            var result = ExtractAndParseJson(response);
            if (result != null)
            {
                return result;
            }

            return new CommandResult
            {
                Sql = response,
                Explanation = "Generated SQL (parsing failed, using raw)",
                IsComplexQuery = response.Contains("JOIN") || response.Contains("GROUP")
            };
        }

        /// <summary>
        /// Robust JSON extraction from LLM response (handles markdown, extra text)
        /// </summary>
        private CommandResult? ExtractAndParseJson(string response)
        {
            try
            {
                // Strategy 1: Extract from ```json ... ``` blocks
                var blockMatch = JsonBlockRegex.Match(response);
                if (blockMatch.Success)
                {
                    var json = blockMatch.Groups[1].Value.Trim();
                    _logger.LogDebug("Extracted JSON from markdown block");
                    return TryDeserialize(json);
                }

                // Strategy 2: Find JSON object with "sql" field
                var objectMatch = JsonObjectRegex.Match(response);
                if (objectMatch.Success)
                {
                    var json = objectMatch.Value.Trim();
                    _logger.LogDebug("Extracted JSON using sql field pattern");
                    return TryDeserialize(json);
                }

                // Strategy 3: Find first { and last }
                var jsonStart = response.IndexOf('{');
                var jsonEnd = response.LastIndexOf('}');
                if (jsonStart >= 0 && jsonEnd > jsonStart)
                {
                    var json = response.Substring(jsonStart, jsonEnd - jsonStart + 1);
                    _logger.LogDebug("Extracted JSON using bracket matching");
                    return TryDeserialize(json);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to extract/parse JSON from LLM response");
            }

            return null;
        }

        private CommandResult? TryDeserialize(string json)
        {
            try
            {
                var result = JsonSerializer.Deserialize<CommandResult>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                return result;
            }
            catch
            {
                return null;
            }
        }

        public async Task<CommandResult> RefineQueryAsync(string contextPrompt,
                                                           string userSpeech,
                                                           string dbType,
                                                           string failedSql,
                                                           string errorMessage)
        {
            // 🛡️ Smart Retry: Extract tables actually used in failed SQL for minimal context
            var minimalContext = ExtractMinimalContext(contextPrompt, failedSql);
            
            var prompt = $"The following SQL query failed with an error. Please analyze the error and generate a corrected SQL query.\n\n" +
                $"RELEVANT SCHEMA (tables mentioned in failed query):\n{minimalContext}\n\n" +
                $"=== CRITICAL RULES FOR CORRECTION ===\n" +
                $"1. DO NOT guess column names. ONLY use column names explicitly listed in the schema above.\n" +
                $"2. If the error says a column does not exist, you MUST find a table in the schema that HAS that column.\n" +
                $"3. If you need a name field but only have an ID, JOIN to the lookup table that contains the name.\n" +
                $"4. NEVER invent columns - verify every column exists in the provided schema.\n\n" +
                $"User Request: {userSpeech}\n\n" +
                $"FAILED SQL:\n{failedSql}\n\n" +
                $"ERROR MESSAGE:\n{errorMessage}\n\n" +
                $"Please generate a CORRECTED SQL query that fixes the error. Consider:\n" +
                $"- Check table and column names EXACTLY match the schema above\n" +
                $"- Check syntax for {dbType} (use correct dialect rules)\n" +
                $"- Check JOIN conditions reference correct columns\n" +
                $"- Ensure WHERE clauses use valid operators\n" +
                $"- If column does not exist, use JOIN to get it from related table\n\n" +
                "Return ONLY valid SQL. Format as JSON:\n" +
                "{\n" +
                "  \"sql\": \"\",\n" +
                "  \"explanation\": \"\",\n" +
                "  \"parameters\": [],\n" +
                "  \"is_complex_query\": true/false,\n" +
                "  \"error_fixed\": \"description of what was corrected\"\n" +
                "}";

            _logger.LogInformation("Refining failed SQL with minimal context (~{ContextLength} chars). Error: {ErrorMessage}",
                minimalContext.Length, errorMessage);

            // Phase 1-A: Enhanced System Prompt with DML SAFETY RULES for refinement
            var refineSystemPrompt = @"You are a SQL debugging expert with STRICT SAFETY PROTOCOLS.

=== MANDATORY DML RULES (VIOLATION = REJECTION) ===
1. NO WHERE, NO ACTION: Any UPDATE or DELETE WITHOUT a specific WHERE clause is FORBIDDEN.
2. NULL VIOLATION: You MUST include ALL columns flagged with [NN] (Not Null) in every INSERT statement.
3. DRAFT ONLY: All DML statements (INSERT/UPDATE/DELETE) MUST be marked as [DRAFT_ACTION] for user confirmation.
4. NO WILDCARD UPDATES: UPDATE without WHERE clause containing specific column values is BLOCKED.
5. CHECK CONSTRAINTS: If a column has [CHK] flag, values MUST satisfy the constraint condition.

=== CONSTRAINT FLAG LEGEND ===
[PK] = Primary Key - Required for UPDATE/DELETE WHERE clauses
[FK] = Foreign Key - Must reference valid existing rows
[NN] = NOT NULL - MUST be included in INSERT statements
[DEF] = Has Default Value - Can omit in INSERT if not [NN]
[CHK] = Check Constraint - Value must satisfy condition

Fix the SQL error while maintaining STRICT SAFETY COMPLIANCE.";

            var llmRequest = new LLMChatRequest
            {
                SystemPrompt = refineSystemPrompt,
                UserPrompt = prompt,
                Temperature = 0.2,
                MaxTokens = 1000
            };

            var llmResponse = await _llmClient.SendAsync(llmRequest);
            var response = llmResponse.Content;

            // Parse JSON response with robust extraction
            var result = ExtractAndParseJson(response);
            if (result != null)
            {
                result.Explanation = $"[CORRECTED] {result.Explanation}";
                return result;
            }

            _logger.LogWarning("Failed to parse refined SQL JSON, using raw response");

            return new CommandResult
            {
                Sql = response,
                Explanation = $"[CORRECTED - parsing failed] SQL refined based on error",
                IsComplexQuery = response.Contains("JOIN") || response.Contains("GROUP")
            };
        }

        /// <summary>
        /// 🛡️ Smart Retry: Extract only tables/columns mentioned in the failed SQL
        /// This reduces token count significantly for retry scenarios
        /// </summary>
        private string ExtractMinimalContext(string fullContextPrompt, string failedSql)
        {
            if (string.IsNullOrWhiteSpace(failedSql))
                return fullContextPrompt; // Fallback to full context

            try
            {
                // Extract table names from SQL
                var tableNames = new List<string>();
                var upperSql = failedSql.ToUpper();

                // Match FROM clause
                var fromMatch = System.Text.RegularExpressions.Regex.Match(upperSql, @"FROM\s+(\w+)");
                if (fromMatch.Success)
                    tableNames.Add(fromMatch.Groups[1].Value);

                // Match JOIN clauses
                var joinMatches = System.Text.RegularExpressions.Regex.Matches(upperSql, @"JOIN\s+(\w+)");
                foreach (System.Text.RegularExpressions.Match match in joinMatches)
                {
                    if (match.Success)
                        tableNames.Add(match.Groups[1].Value);
                }

                // Match UPDATE/INSERT/DELETE table
                var updateMatch = System.Text.RegularExpressions.Regex.Match(upperSql, @"UPDATE\s+(\w+)");
                if (updateMatch.Success)
                    tableNames.Add(updateMatch.Groups[1].Value);

                var insertMatch = System.Text.RegularExpressions.Regex.Match(upperSql, @"INTO\s+(\w+)");
                if (insertMatch.Success)
                    tableNames.Add(insertMatch.Groups[1].Value);

                tableNames = tableNames.Distinct().ToList();

                if (!tableNames.Any())
                    return fullContextPrompt; // Could not extract tables, use full context

                // Parse full context and extract only relevant tables
                var lines = fullContextPrompt.Split('\n').ToList();
                var minimalLines = new List<string>();
                var includeTable = false;
                var tablesIncluded = 0;

                foreach (var line in lines)
                {
                    // Check if this line starts a table definition
                    if (line.StartsWith("Table:", StringComparison.OrdinalIgnoreCase))
                    {
                        var tableName = line.Substring(6).Trim();
                        includeTable = tableNames.Any(t => 
                            t.Equals(tableName, StringComparison.OrdinalIgnoreCase) ||
                            tableName.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                            t.Contains(tableName, StringComparison.OrdinalIgnoreCase));
                        
                        if (includeTable)
                            tablesIncluded++;
                    }

                    if (includeTable)
                    {
                        minimalLines.Add(line);
                    }

                    // Empty line ends a table definition
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        includeTable = false;
                    }
                }

                if (tablesIncluded == 0)
                    return fullContextPrompt; // No tables matched, use full context

                _logger.LogInformation(
                    "🎯 Minimal context extracted: {IncludedTables}/{TotalTables} tables | Lines: {MinimalLines}/{TotalLines}",
                    tablesIncluded, tableNames.Count, minimalLines.Count, lines.Count);

                return string.Join("\n", minimalLines);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to extract minimal context, using full context");
                return fullContextPrompt;
            }
        }
    }
}
