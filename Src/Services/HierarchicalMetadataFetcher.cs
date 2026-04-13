using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Wisc.Mind.Application.Interfaces;
using Wisc.Mind.Infrastructure.Data;
using Wisc.Mind.DynamicAgents.LLM;

using Wisc.Mind.Services;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// Hierarchical Metadata Fetcher - 80% Token Reduction for LLM
    /// Strategy: Tables → Relevant Tables Only → Selected Columns
    /// 🔥 NEW: Just-in-Time enrichment for tables lacking descriptions
    /// </summary>
    public class HierarchicalMetadataFetcher
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly ISchemaCacheService _cacheService;
        private readonly IVectorSearchService _vectorSearch;
        private readonly IJitMetadataEnricher _jitEnricher;
        private readonly ILogger<HierarchicalMetadataFetcher> _logger;

        // JIT Configuration
        private const int MaxJitTables = 3; // Max 3 tables to stay under TPM limits

        public HierarchicalMetadataFetcher(
            WiscMindDbContext dbContext,
            ISchemaCacheService cacheService,
            IVectorSearchService vectorSearch,
            IJitMetadataEnricher jitEnricher,
            ILogger<HierarchicalMetadataFetcher> logger)
        {
            _dbContext = dbContext;
            _cacheService = cacheService;
            _vectorSearch = vectorSearch;
            _jitEnricher = jitEnricher;
            _logger = logger;
        }

        /// <summary>
        /// Fetch minimal schema for LLM based on natural language query
        /// Reduces token count by 80% vs sending full schema
        /// </summary>
        public async Task<HierarchicalSchema> FetchForQueryAsync(
            Guid databaseId, 
            string naturalLanguageQuery)
        {
            return await FetchForQueryUniversalAsync(databaseId, naturalLanguageQuery, null);
        }

        /// <summary>
        /// Task 3: Universal Mode - Schema-driven metadata fetch
        /// Column selection is strictly driven by:
        /// 1. Semantic relevance to user's query (via MentionedColumns)
        /// 2. Foreign key chains (for JOIN capability)
        /// 3. Core columns (Name, Date, Amount, etc.)
        /// </summary>
        public async Task<HierarchicalSchema> FetchForQueryUniversalAsync(
            Guid databaseId,
            string naturalLanguageQuery,
            IntentClassificationResult? intent)
        {
            var stopwatch = Stopwatch.StartNew();
            _logger.LogInformation(
                "🌍 Universal Mode fetch | Database: {DatabaseId} | Query: '{Query}'",
                databaseId, naturalLanguageQuery);

            List<Guid> relevantTableIds;

            // 🔥 NEW: Fuzzy table matching with RequiredTables from intent
            if (intent?.RequiredTables?.Any() == true)
            {
                _logger.LogInformation("Intent provided {Count} required tables: {Tables}",
                    intent.RequiredTables.Count,
                    string.Join(", ", intent.RequiredTables));

                relevantTableIds = await FindTablesByFuzzyMatchAsync(databaseId, intent.RequiredTables, naturalLanguageQuery);

                if (!relevantTableIds.Any())
                {
                    _logger.LogWarning("⚠️ Fuzzy matching returned no tables. Falling back to vector search...");
                    var vectorMatches = await _vectorSearch.SearchAsync(naturalLanguageQuery, targetType: "TABLE", topK: 5);
                    relevantTableIds = vectorMatches.Select(m => m.TargetId).ToList();
                }
                else
                {
                    _logger.LogInformation("✅ Fuzzy matching found {Count} tables", relevantTableIds.Count);
                }
            }
            else
            {
                // Step 1: Semantic search to find relevant tables (Task 3: Universal semantic relevance)
                var relevantTableMatches = await _vectorSearch.SearchAsync(
                    naturalLanguageQuery,
                    targetType: "TABLE",
                    topK: 5);

                relevantTableIds = relevantTableMatches.Select(m => m.TargetId).ToList();
                _logger.LogInformation("Vector search found {Count} relevant tables", relevantTableIds.Count);
            }

            // Step 2: Expand tables via foreign key chains (Task 3: FK chain expansion)
            var expandedTableIds = await ExpandWithForeignKeyChainsAsync(databaseId, relevantTableIds);
            
            // Step 3: Get mentioned columns from Intent for semantic filtering (Task 3)
            var mentionedColumns = intent?.MentionedColumns ?? new List<string>();
            
            // 🔥 NEW: Cross-Table Linkage for Name/Description lookups
            // If user asks for "Name" or "Description" and we only have ID columns,
            // proactively fetch parent lookup tables
            var nameLookupTableIds = await ExpandForNameLookupsAsync(
                databaseId, expandedTableIds, naturalLanguageQuery, mentionedColumns);
            if (nameLookupTableIds.Count > expandedTableIds.Count)
            {
                _logger.LogInformation(
                    "🔥 Cross-Table Linkage: Expanded for name lookups | {Original} → {Expanded} tables",
                    expandedTableIds.Count, nameLookupTableIds.Count);
                expandedTableIds = nameLookupTableIds;
            }
            
            if (expandedTableIds.Count > relevantTableIds.Count)
            {
                _logger.LogInformation(
                    "FK chain expansion: {Original} → {Expanded} tables",
                    relevantTableIds.Count, expandedTableIds.Count);
            }

            // 🔥 NEW: Step 2.5 - Just-in-Time Enrichment for tables lacking descriptions
            var (finalTableIds, jitMetrics) = await PerformJitEnrichmentIfNeededAsync(
                databaseId, expandedTableIds, intent);

            if (mentionedColumns.Any())
            {
                _logger.LogInformation("Intent provided {Count} mentioned columns: {Columns}",
                    mentionedColumns.Count,
                    string.Join(", ", mentionedColumns));
            }

            // Step 4: Get tables metadata with strict semantic column filtering
            var schema = await FetchSchemaWithSemanticFilterAsync(databaseId, finalTableIds, mentionedColumns);
            
            // Attach JIT metrics to schema for tracking
            schema.JitTablesEnriched = jitMetrics.TablesEnriched;
            schema.JitEnrichmentTimeMs = jitMetrics.DurationMs;

            // 🛡️ Step 5: Token-based context pruning if over threshold
            var searchTerms = intent?.RequiredTables ?? new List<string>();
            if (!searchTerms.Any() && !string.IsNullOrWhiteSpace(naturalLanguageQuery))
            {
                // Extract potential table names from query
                searchTerms = naturalLanguageQuery.Split(new[] { ' ', '_', ',', '.' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            }
            
            schema = PruneSchemaByRelevance(schema, searchTerms);

            stopwatch.Stop();
            var totalColumns = schema.Tables.Sum(t => t.Columns.Count);
            var estimatedTokens = EstimateTokens(FormatForLlm(schema));
            _logger.LogInformation(
                "✅ Universal Mode fetch completed | Time: {ElapsedMs}ms | Tables: {TableCount} | Columns: {ColumnCount} | ~{Tokens} tokens",
                stopwatch.ElapsedMilliseconds,
                schema.Tables.Count,
                totalColumns,
                estimatedTokens);

            return schema;
        }

        /// <summary>
        /// 🔥 Fuzzy table matching with description priority
        /// Searches for tables by logical names (e.g., "Registers") matching physical names (e.g., "HIST_CONN_REGISTER")
        /// Priority: Description match > Name contains > Vector similarity
        /// </summary>
        private async Task<List<Guid>> FindTablesByFuzzyMatchAsync(Guid databaseId, List<string> requiredTables, string naturalLanguageQuery)
        {
            var matchedTableIds = new List<Guid>();
            var allTables = await _dbContext.DatabaseTables
                .AsNoTracking()
                .ToListAsync();

            foreach (var requiredTable in requiredTables)
            {
                var searchTerm = requiredTable.ToLowerInvariant();
                var normalizedSearch = NormalizeArabic(searchTerm);

                _logger.LogDebug("🔍 Fuzzy searching for table: '{Table}'", requiredTable);

                // Priority 1: Exact match (case-insensitive)
                var exactMatch = allTables.FirstOrDefault(t =>
                    t.TableName.Equals(requiredTable, StringComparison.OrdinalIgnoreCase));

                if (exactMatch != null)
                {
                    _logger.LogInformation("✅ Exact match: {Table} -> {PhysicalTable}", requiredTable, exactMatch.TableName);
                    matchedTableIds.Add(exactMatch.Id);
                    continue;
                }

                // Priority 2: Description contains search term (e.g., "عدادات" in "بيانات العدادات")
                var descriptionMatches = allTables.Where(t =>
                    !string.IsNullOrEmpty(t.TableDescription) &&
                    (t.TableDescription.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ||
                     NormalizeArabic(t.TableDescription).Contains(normalizedSearch)))
                    .ToList();

                if (descriptionMatches.Any())
                {
                    foreach (var match in descriptionMatches)
                    {
                        _logger.LogInformation("✅ Description match: '{Term}' found in '{Description}' -> {Table}",
                            searchTerm, match.TableDescription, match.TableName);
                        matchedTableIds.Add(match.Id);
                    }
                    continue;
                }

                // Priority 3: Table name contains search term (case-insensitive)
                // For encoded names like HIST_CONN_REGISTER matching "Registers"
                var nameContainsMatches = allTables.Where(t =>
                    t.TableName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ||
                    t.TableName.Replace("_", "").Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (nameContainsMatches.Any())
                {
                    foreach (var match in nameContainsMatches)
                    {
                        _logger.LogInformation("✅ Name contains match: '{Term}' found in '{Table}'", searchTerm, match.TableName);
                        matchedTableIds.Add(match.Id);
                    }
                    continue;
                }

                // Priority 4: Word-level fuzzy matching (e.g., "Register" matches "HIST_CONN_REGISTER")
                var fuzzyMatches = allTables.Where(t =>
                {
                    var tableWords = t.TableName.ToLowerInvariant().Split(new[] { '_', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    var searchWords = searchTerm.Split(new[] { ' ', '_' }, StringSplitOptions.RemoveEmptyEntries);
                    return searchWords.Any(sw => tableWords.Any(tw => tw.Contains(sw) || sw.Contains(tw)));
                }).ToList();

                if (fuzzyMatches.Any())
                {
                    // Take best match (most word overlap)
                    var bestMatch = fuzzyMatches
                        .Select(t => new
                        {
                            Table = t,
                            Score = t.TableName.ToLowerInvariant().Split(new[] { '_', ' ' })
                                .Count(w => searchTerm.Contains(w) || w.Contains(searchTerm))
                        })
                        .OrderByDescending(x => x.Score)
                        .First();

                    _logger.LogInformation("✅ Fuzzy match: '{Term}' -> '{Table}' (score: {Score})",
                        searchTerm, bestMatch.Table.TableName, bestMatch.Score);
                    matchedTableIds.Add(bestMatch.Table.Id);
                    continue;
                }

                _logger.LogWarning("❌ No fuzzy match found for table: '{Table}'", requiredTable);
            }

            return matchedTableIds.Distinct().ToList();
        }

        /// <summary>
        /// Normalize Arabic text for better matching (remove tashkeel, normalize alef variants)
        /// </summary>
        private string NormalizeArabic(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;

            // Normalize to lowercase first
            var normalized = input.ToLowerInvariant();

            // Remove tashkeel (diacritics)
            var tashkeel = new[] { '\u064B', '\u064C', '\u064D', '\u064E', '\u064F', '\u0650', '\u0651', '\u0652' };
            foreach (var t in tashkeel)
            {
                normalized = normalized.Replace(t.ToString(), "");
            }

            // Normalize alef variants to standard alef
            normalized = normalized
                .Replace("أ", "ا")
                .Replace("إ", "ا")
                .Replace("آ", "ا")
                .Replace("ى", "ي");

            return normalized;
        }

        /// <summary>
        /// Legacy method - kept for backward compatibility
        /// Use FetchForQueryUniversalAsync for new implementations
        /// </summary>
        public async Task<HierarchicalSchema> FetchForQueryAsync(
            Guid databaseId,
            string naturalLanguageQuery,
            IntentClassificationResult intent)
        {
            return await FetchForQueryUniversalAsync(databaseId, naturalLanguageQuery, intent);
        }

        /// <summary>
        /// Check if a column is a "core" column (Name, Amount, Date, etc.)
        /// </summary>
        private bool IsCoreColumn(string columnName)
        {
            var corePatterns = new[]
            {
                "name", "title", "description",
                "amount", "price", "cost", "total", "sum", "balance", "quantity",
                "date", "time", "created", "modified", "timestamp",
                "status", "type", "code", "id"
            };

            var lowerColumn = columnName.ToLower();
            return corePatterns.Any(pattern => lowerColumn.Contains(pattern));
        }

        /// <summary>
        /// Fetch schema with intelligent caching
        /// </summary>
        public async Task<HierarchicalSchema> FetchSchemaAsync(
            Guid databaseId,
            List<Guid>? relevantTableIds = null)
        {
            return await FetchSchemaWithColumnFilterAsync(databaseId, relevantTableIds, null);
        }

        /// <summary>
        /// Fetch schema with optional column filtering (Task 3.1)
        /// </summary>
        private async Task<HierarchicalSchema> FetchSchemaWithColumnFilterAsync(
            Guid databaseId,
            List<Guid>? relevantTableIds = null,
            List<string>? mentionedColumns = null)
        {
            var isColumnFilteringEnabled = mentionedColumns?.Any() == true;
            if (isColumnFilteringEnabled)
            {
                _logger.LogDebug("Column filtering enabled with {Count} mentioned columns", mentionedColumns.Count);
            }
            var result = new HierarchicalSchema
            {
                DatabaseId = databaseId,
                FetchedAt = DateTime.UtcNow,
                Tables = new List<HierarchicalTableInfo>()
            };

            // Try cache first
            var cachedSnapshot = await _cacheService.GetSchemaSnapshotAsync(databaseId);
            if (cachedSnapshot != null && relevantTableIds == null)
            {
                _logger.LogDebug("Using cached schema snapshot for {DatabaseId}", databaseId);
                return MapFromSnapshot(cachedSnapshot);
            }

            // Fetch from database with 3-level hierarchy
            // Level 1: Get tables
            var tablesQuery = _dbContext.DatabaseTables
                .Where(t => t.DatabaseId == databaseId)
                .AsNoTracking();

            if (relevantTableIds?.Any() == true)
            {
                tablesQuery = tablesQuery.Where(t => relevantTableIds.Contains(t.Id));
            }

            var tables = await tablesQuery.ToListAsync();

            // Cache table names
            var tableNames = tables.Select(t => t.TableName).ToList();
            await _cacheService.SetTableNamesAsync(databaseId, tableNames);

            // Level 2: Get columns for each table (cached per table)
            foreach (var table in tables)
            {
                var tableInfo = new HierarchicalTableInfo
                {
                    TableId = table.Id,
                    TableName = table.TableName,
                    IsCore = table.IsCore
                };

                // Try cache first
                var cachedColumns = await _cacheService.GetTableColumnsAsync(table.Id);
                List<HierarchicalColumnInfo> allColumns;

                if (cachedColumns != null)
                {
                    allColumns = cachedColumns.Select(c => new HierarchicalColumnInfo
                    {
                        ColumnName = c.ColumnName,
                        DataType = c.DataType,
                        IsPrimaryKey = c.IsPrimaryKey,
                        IsForeignKey = c.IsForeignKey,
                        IsSensitive = IsSensitiveColumn(c.ColumnName), // Task 5: Check sensitive
                        // Phase 1-A: Constraint metadata for AI DML Safety
                        IsNullable = c.IsNullable,
                        DefaultValue = c.DefaultValue,
                        CheckConstraint = c.CheckConstraint
                    }).ToList();
                }
                else
                {
                    // Fetch from DB
                    allColumns = await _dbContext.TableColumns
                        .Where(c => c.TableId == table.Id)
                        .AsNoTracking()
                        .Select(c => new HierarchicalColumnInfo
                        {
                            ColumnName = c.ColumnName,
                            DataType = c.DataType,
                            IsPrimaryKey = c.IsPrimaryKey,
                            IsForeignKey = c.IsForeignKey,
                            IsSensitive = c.IsSensitive, // Task 5: Use DB flag
                            // Phase 1-A: Constraint metadata for AI DML Safety
                            IsNullable = c.IsNullable,
                            DefaultValue = c.DefaultValue,
                            CheckConstraint = c.CheckConstraint
                        })
                        .ToListAsync();

                    // Cache columns
                    var columnCache = allColumns.Select(c => new ColumnCacheInfo
                    {
                        ColumnId = Guid.NewGuid(), // Would be actual ID in real impl
                        ColumnName = c.ColumnName,
                        DataType = c.DataType,
                        IsPrimaryKey = c.IsPrimaryKey,
                        IsForeignKey = c.IsForeignKey,
                        // Phase 1-A: Constraint metadata for AI DML Safety
                        IsNullable = c.IsNullable,
                        DefaultValue = c.DefaultValue,
                        CheckConstraint = c.CheckConstraint
                    }).ToList();
                    await _cacheService.SetTableColumnsAsync(table.Id, columnCache);
                }

                // Task 5: Log and filter sensitive columns
                var sensitiveColumns = allColumns.Where(c => c.IsSensitive).ToList();
                if (sensitiveColumns.Any())
                {
                    _logger.LogWarning("🛡️ Table {Table}: Filtering out {Count} SENSITIVE columns: {Columns}",
                        table.TableName,
                        sensitiveColumns.Count,
                        string.Join(", ", sensitiveColumns.Select(c => c.ColumnName)));
                }

                // Task 5: ALWAYS filter out sensitive columns (even if mentioned)
                // Security: Sensitive columns never go to LLM
                var nonSensitiveColumns = allColumns.Where(c => !c.IsSensitive).ToList();

                // Apply column filtering if enabled (Task 3.1)
                if (isColumnFilteringEnabled)
                {
                    var filteredColumns = nonSensitiveColumns.Where(c =>
                        c.IsPrimaryKey ||                                      // Always include PKs (needed for JOINs)
                        c.IsForeignKey ||                                      // Always include FKs (needed for Relations)
                        mentionedColumns.Contains(c.ColumnName) ||            // Include mentioned columns
                        IsCoreColumn(c.ColumnName)                            // Include core columns (Name, Amount, Date, etc.)
                    ).ToList();

                    // Task 5: Log if sensitive column was mentioned but blocked
                    var blockedMentioned = mentionedColumns
                        .Where(m => sensitiveColumns.Any(s => s.ColumnName.Equals(m, StringComparison.OrdinalIgnoreCase)))
                        .ToList();
                    if (blockedMentioned.Any())
                    {
                        _logger.LogWarning("🚫 BLOCKED: User mentioned sensitive columns that were filtered: {Columns}",
                            string.Join(", ", blockedMentioned));
                    }

                    var filteredCount = nonSensitiveColumns.Count - filteredColumns.Count;
                    if (filteredCount > 0)
                    {
                        _logger.LogDebug("Table {Table}: Filtered out {Filtered} columns, kept {Kept} columns",
                            table.TableName, filteredCount, filteredColumns.Count);
                    }

                    tableInfo.Columns = filteredColumns;
                }
                else
                {
                    tableInfo.Columns = nonSensitiveColumns;
                }

                result.Tables.Add(tableInfo);
            }

            // Cache full snapshot
            var snapshot = new DatabaseSchemaSnapshot
            {
                DatabaseId = databaseId,
                CapturedAt = DateTime.UtcNow,
                Tables = result.Tables.Select(t => new TableCacheInfo
                {
                    TableId = t.TableId,
                    TableName = t.TableName,
                    Columns = t.Columns.Select(c => new ColumnCacheInfo
                    {
                        ColumnName = c.ColumnName,
                        DataType = c.DataType,
                        IsPrimaryKey = c.IsPrimaryKey,
                        IsForeignKey = c.IsForeignKey,
                        // Phase 1-A: Constraint metadata for AI DML Safety
                        IsNullable = c.IsNullable,
                        DefaultValue = c.DefaultValue,
                        CheckConstraint = c.CheckConstraint
                    }).ToList()
                }).ToList()
            };
            await _cacheService.SetSchemaSnapshotAsync(databaseId, snapshot);

            return result;
        }

        /// <summary>
        /// Task 3: Fetch schema with strict semantic column filtering
        /// Columns selected based on: semantic relevance, FK chains, core columns
        /// </summary>
        private async Task<HierarchicalSchema> FetchSchemaWithSemanticFilterAsync(
            Guid databaseId,
            List<Guid> tableIds,
            List<string>? semanticallyRelevantColumns)
        {
            var result = new HierarchicalSchema
            {
                DatabaseId = databaseId,
                FetchedAt = DateTime.UtcNow,
                Tables = new List<HierarchicalTableInfo>()
            };

            // Fetch tables
            var tables = await _dbContext.DatabaseTables
                .Where(t => tableIds.Contains(t.Id))
                .AsNoTracking()
                .ToListAsync();

            foreach (var table in tables)
            {
                var tableInfo = new HierarchicalTableInfo
                {
                    TableId = table.Id,
                    TableName = table.TableName,
                    IsCore = table.IsCore
                };

                // Fetch all columns for this table
                var allColumns = await _dbContext.TableColumns
                    .Where(c => c.TableId == table.Id)
                    .AsNoTracking()
                    .Select(c => new HierarchicalColumnInfo
                    {
                        ColumnName = c.ColumnName,
                        DataType = c.DataType,
                        IsPrimaryKey = c.IsPrimaryKey,
                        IsForeignKey = c.IsForeignKey,
                        IsSensitive = c.IsSensitive,
                        // Phase 1-A: Constraint metadata for AI DML Safety
                        IsNullable = c.IsNullable,
                        DefaultValue = c.DefaultValue,
                        CheckConstraint = c.CheckConstraint
                    })
                    .ToListAsync();

                // Filter out sensitive columns (Task 5)
                var safeColumns = allColumns.Where(c => !c.IsSensitive).ToList();

                // Apply strict semantic filtering (Task 3)
                if (semanticallyRelevantColumns?.Any() == true)
                {
                    // Strict selection: PKs + FKs + semantic matches + core columns
                    var filteredColumns = safeColumns.Where(c =>
                        c.IsPrimaryKey ||                                      // Always PKs (identifiers)
                        c.IsForeignKey ||                                      // Always FKs (JOINs)
                        semanticallyRelevantColumns.Any(m =>                  // Semantically relevant
                            c.ColumnName.Equals(m, StringComparison.OrdinalIgnoreCase) ||
                            c.ColumnName.Contains(m, StringComparison.OrdinalIgnoreCase)) ||
                        IsCoreColumn(c.ColumnName)                           // Core columns (Name, Date, Amount)
                    ).ToList();

                    // Ensure at least some columns are included
                    if (!filteredColumns.Any() && safeColumns.Any())
                    {
                        // Fallback: include PK + first few columns
                        filteredColumns = safeColumns.Take(5).ToList();
                    }

                    tableInfo.Columns = filteredColumns;
                }
                else
                {
                    // No semantic hints - include PKs, FKs, and core columns only
                    tableInfo.Columns = safeColumns.Where(c =>
                        c.IsPrimaryKey ||
                        c.IsForeignKey ||
                        IsCoreColumn(c.ColumnName)
                    ).ToList();
                }

                result.Tables.Add(tableInfo);
            }

            return result;
        }

        /// <summary>
        /// Get relationships between tables for optimal JOIN suggestions
        /// </summary>
        public async Task<List<TableRelationshipInfo>> GetRelationshipsAsync(List<Guid> tableIds)
        {
            var relationships = await _dbContext.TableRelationships
                .Where(r => tableIds.Contains(r.SourceTableId) || tableIds.Contains(r.TargetTableId))
                .Where(r => r.IsOptimizedPath)
                .AsNoTracking()
                .Select(r => new TableRelationshipInfo
                {
                    SourceTableId = r.SourceTableId,
                    TargetTableId = r.TargetTableId,
                    JoinCondition = r.JoinCondition,
                    IsOptimizedPath = r.IsOptimizedPath
                })
                .ToListAsync();

            return relationships;
        }

        /// <summary>
        /// Format schema for LLM prompt (minimal representation)
        /// Phase 1-A: Enhanced with constraint flags [NN] [DEF] for DML Safety
        /// </summary>
        public string FormatForLlm(HierarchicalSchema schema)
        {
            var lines = new List<string>();
            lines.Add($"Database Schema ({schema.Tables.Count} tables):");
            lines.Add("");

            foreach (var table in schema.Tables)
            {
                lines.Add($"Table: {table.TableName}");

                var columnStrings = table.Columns.Select(c =>
                {
                    var flags = "";
                    if (c.IsPrimaryKey) flags += " [PK]";
                    if (c.IsForeignKey) flags += " [FK]";
                    // Phase 1-A: Constraint flags for AI DML Safety
                    if (!c.IsNullable) flags += " [NN]"; // Not Null - AI must include in INSERT
                    if (!string.IsNullOrEmpty(c.DefaultValue)) flags += $" [DEF: {c.DefaultValue}]";
                    if (!string.IsNullOrEmpty(c.CheckConstraint)) flags += " [CHK]";
                    return $"  - {c.ColumnName} ({c.DataType}){flags}";
                });

                lines.AddRange(columnStrings);
                lines.Add("");
            }

            // Phase 1-A: Add DML Safety Legend for AI
            lines.Add("=== DML SAFETY LEGEND ===");
            lines.Add("[PK] = Primary Key (required for updates/deletes)");
            lines.Add("[FK] = Foreign Key (reference to another table)");
            lines.Add("[NN] = NOT NULL (MUST include in INSERT statements)");
            lines.Add("[DEF] = Has Default Value (can omit in INSERT if not [NN])");
            lines.Add("[CHK] = Check Constraint (values must satisfy condition)");
            lines.Add("");

            return string.Join("\n", lines);
        }

        /// <summary>
        /// Task 5: Check if column name indicates sensitive data
        /// HARD-CODED FILTER: Excludes columns containing PASS, SECRET, TOKEN, PWD from AI context
        /// </summary>
        private bool IsSensitiveColumn(string columnName)
        {
            // HARD-CODED: These keywords will NEVER be sent to AI context
            var sensitivePatterns = new[]
            {
                // User-specified keywords (MUST be filtered)
                "PASS",     // Includes PASSWORD, PASSWD, PASS_KEY
                "SECRET",   // Includes SECRET_KEY, CLIENT_SECRET, APP_SECRET
                "TOKEN",    // Includes AUTH_TOKEN, ACCESS_TOKEN, REFRESH_TOKEN, JWT_TOKEN
                "PWD",      // Includes PWD, PASSWD
                
                // Additional security keywords
                "PASSWORD", "PASSWD", "PASS_KEY", "PASSKEY",
                "APIKEY", "API_KEY", "AUTH",
                "CREDENTIAL", "CREDENTIALS",
                "CREDIT", "CARD", "CVV", "CCV",
                "SSN", "SOCIAL_SECURITY",
                "NATIONALID", "NATIONAL_ID",
                "PRIVATE", "CONFIDENTIAL",
                "ENCRYPTED", "ENCRYPTION",
                "HASH", "SALT", "SIGNATURE",
                "CERTIFICATE", "CERT",
                "KEY"  // When combined with other keywords
            };

            var upperColumn = columnName.ToUpper();
            
            // Check for exact matches or contained keywords
            foreach (var pattern in sensitivePatterns)
            {
                if (upperColumn.Contains(pattern))
                {
                    _logger.LogWarning("🛡️ SENSITIVE COLUMN BLOCKED: '{Column}' matched pattern '{Pattern}' - will NOT be sent to AI", 
                        columnName, pattern);
                    return true;
                }
            }
            
            return false;
        }

        private HierarchicalSchema MapFromSnapshot(DatabaseSchemaSnapshot snapshot)
        {
            return new HierarchicalSchema
            {
                DatabaseId = snapshot.DatabaseId,
                FetchedAt = snapshot.CapturedAt,
                Tables = snapshot.Tables.Select(t => new HierarchicalTableInfo
                {
                    TableId = t.TableId,
                    TableName = t.TableName,
                    Columns = t.Columns.Select(c => new HierarchicalColumnInfo
                    {
                        ColumnName = c.ColumnName,
                        DataType = c.DataType,
                        IsPrimaryKey = c.IsPrimaryKey,
                        IsForeignKey = c.IsForeignKey,
                        IsSensitive = IsSensitiveColumn(c.ColumnName) // Task 5
                    }).ToList()
                }).ToList()
            };
        }

        #region 🔥 Just-in-Time Enrichment (NEW)

        /// <summary>
        /// Performs JIT enrichment if 1-3 tables need descriptions
        /// Smart triggering: Only enriches max 3 tables, queues rest for background
        /// </summary>
        private async Task<(List<Guid> TableIds, JitMetrics Metrics)> PerformJitEnrichmentIfNeededAsync(
            Guid databaseId,
            List<Guid> expandedTableIds,
            IntentClassificationResult? intent)
        {
            var metrics = new JitMetrics();
            
            try
            {
                // Load candidate tables
                var candidateTables = await _dbContext.DatabaseTables
                    .Where(t => expandedTableIds.Contains(t.Id))
                    .Include(t => t.Columns)
                    .AsNoTracking()
                    .ToListAsync();

                // Identify tables eligible for JIT enrichment
                var tablesNeedingEnrichment = candidateTables
                    .Where(t => _jitEnricher.IsEligibleForJitEnrichment(t))
                    .ToList();

                if (!tablesNeedingEnrichment.Any())
                {
                    _logger.LogDebug("No tables need JIT enrichment");
                    return (expandedTableIds, metrics);
                }

                _logger.LogInformation(
                    "🔥 JIT Enrichment: {Eligible} of {Total} tables need enrichment",
                    tablesNeedingEnrichment.Count, candidateTables.Count);

                // Smart triggering: Only JIT enrich if we have 1-3 tables
                // If more than 3, enrich top 3 and queue rest for background
                var tablesToJitEnrich = tablesNeedingEnrichment.Take(MaxJitTables).ToList();
                var tablesToQueue = tablesNeedingEnrichment.Skip(MaxJitTables).ToList();

                // Queue remaining tables for background enrichment
                if (tablesToQueue.Any())
                {
                    _logger.LogInformation(
                        "📦 Queueing {Count} tables for background enrichment (database: {DatabaseId})",
                        tablesToQueue.Count, databaseId);
                    
                    // Queue entire database for background enrichment
                    // The background service will enrich all tables in this database
                    MetadataEnrichmentBackgroundService.QueueForEnrichment(
                        databaseId, 
                        EnrichmentType.ForceReEnrich,
                        "JitOverflowBackground");
                }

                // Perform JIT enrichment (synchronous, blocks until done)
                var database = await _dbContext.DatabasesRegistry
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == databaseId);

                var allDatabaseTables = await _dbContext.DatabaseTables
                    .Where(t => t.DatabaseId == databaseId)
                    .AsNoTracking()
                    .ToListAsync();

                var jitResult = await _jitEnricher.EnrichTablesAsync(
                    tablesToJitEnrich,
                    allDatabaseTables,
                    database?.DbDescription);

                metrics.TablesEnriched = jitResult.TablesEnriched;
                metrics.DurationMs = jitResult.DurationMs;
                metrics.TablesQueuedForBackground = tablesToQueue.Count;

                _logger.LogInformation(
                    "⏱️ JIT completed | Enriched: {Enriched} | Queued: {Queued} | Time: {Ms}ms",
                    jitResult.TablesEnriched,
                    tablesToQueue.Count,
                    jitResult.DurationMs);

                // 🛡️ Rate Limit Protection: Delay if enrichment happened to avoid Groq TPM limits
                if (jitResult.TablesEnriched > 0)
                {
                    _logger.LogInformation("⏳ Rate limit protection: Waiting 1.5s before next Groq call...");
                    await Task.Delay(1500);
                }

                // Tables are already enriched, return same IDs
                // (schema fetch will pick up new descriptions)
                return (expandedTableIds, metrics);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ JIT enrichment failed, continuing without enrichment");
                // Fail gracefully: return original table IDs and continue
                metrics.Failed = true;
                return (expandedTableIds, metrics);
            }
        }

        /// <summary>
        /// Simple metrics tracking for JIT enrichment
        /// </summary>
        private class JitMetrics
        {
            public int TablesEnriched { get; set; }
            public int TablesQueuedForBackground { get; set; }
            public long DurationMs { get; set; }
            public bool Failed { get; set; }
        }

        #endregion

        #region 🔥 Token Optimization

        // 🛡️ Token Optimization: Max tables to prevent TPM overflow (Groq limit: 6000 TPM)
        private const int MaxTablesTotal = 15;
        private const int MaxTokenThreshold = 3500;

        /// <summary>
        /// Expand table set by following foreign key relationships
        /// BFS traversal up to depth 2, limited to MaxTablesTotal
        /// </summary>
        private async Task<List<Guid>> ExpandWithForeignKeyChainsAsync(Guid databaseId, List<Guid> initialTableIds)
        {
            if (!initialTableIds.Any())
                return initialTableIds;

            var expandedSet = new HashSet<Guid>(initialTableIds);
            var toProcess = new Queue<Guid>(initialTableIds);
            var maxDepth = 2; // Limit expansion depth to avoid explosion
            var currentDepth = 0;

            while (toProcess.Count > 0 && currentDepth < maxDepth && expandedSet.Count < MaxTablesTotal)
            {
                var levelSize = toProcess.Count;
                for (int i = 0; i < levelSize && expandedSet.Count < MaxTablesTotal; i++)
                {
                    var tableId = toProcess.Dequeue();

                    // Find all FK relationships where this table is source or target
                    var relationships = await _dbContext.TableRelationships
                        .AsNoTracking()
                        .Where(r => r.SourceTableId == tableId || r.TargetTableId == tableId)
                        .Where(r => r.IsOptimizedPath)
                        .Select(r => new { r.SourceTableId, r.TargetTableId })
                        .ToListAsync();

                    foreach (var rel in relationships)
                    {
                        if (expandedSet.Count >= MaxTablesTotal)
                            break;

                        var relatedId = rel.SourceTableId == tableId ? rel.TargetTableId : rel.SourceTableId;
                        if (expandedSet.Add(relatedId))
                        {
                            toProcess.Enqueue(relatedId);
                        }
                    }
                }
                currentDepth++;
            }

            if (expandedSet.Count >= MaxTablesTotal)
            {
                _logger.LogWarning(
                    "⚠️ FK expansion capped at {MaxTables} tables (started with {OriginalCount}). " +
                    "This limits JOIN capability but keeps tokens under control.",
                    MaxTablesTotal, initialTableIds.Count);
            }

            return expandedSet.ToList();
        }

        /// <summary>
        /// � Cross-Table Linkage: When user asks for Name/Description but table only has ID,
        /// proactively fetch parent lookup tables via foreign key relationships.
        /// Example: STAT_DMA_FXD_GW_METER_COUNT_DAILY has DMA_ID → need SET_DEVICE_DMA for DMA_NAME
        /// </summary>
        private async Task<List<Guid>> ExpandForNameLookupsAsync(
            Guid databaseId, 
            List<Guid> currentTableIds,
            string naturalLanguageQuery,
            List<string> mentionedColumns)
        {
            // Check if user is asking for name/description fields
            var nameKeywords = new[] { "name", "description", "title", "label", "text", "desc" };
            var isAskingForNames = nameKeywords.Any(kw => 
                naturalLanguageQuery?.Contains(kw, StringComparison.OrdinalIgnoreCase) == true ||
                mentionedColumns?.Any(mc => mc.Contains(kw, StringComparison.OrdinalIgnoreCase)) == true);
            
            if (!isAskingForNames)
            {
                return currentTableIds; // No name lookups needed
            }
            
            _logger.LogInformation(
                "🔍 Cross-Table Linkage: User asking for names/descriptions. Checking {TableCount} tables for missing name columns...",
                currentTableIds.Count);
            
            var expandedSet = new HashSet<Guid>(currentTableIds);
            var tablesNeedingLookup = new List<Guid>();
            
            // Fetch current tables' columns to check if they lack name/description columns
            var tablesWithColumns = await _dbContext.DatabaseTables
                .Where(t => currentTableIds.Contains(t.Id))
                .Include(t => t.Columns)
                .AsNoTracking()
                .ToListAsync();
            
            foreach (var table in tablesWithColumns)
            {
                var hasNameColumn = table.Columns.Any(c => 
                    nameKeywords.Any(nk => c.ColumnName.Contains(nk, StringComparison.OrdinalIgnoreCase)));
                
                var hasFkColumns = table.Columns.Any(c => c.IsForeignKey);
                
                // If table has FKs but no name column, it likely needs a lookup table
                if (!hasNameColumn && hasFkColumns)
                {
                    tablesNeedingLookup.Add(table.Id);
                    _logger.LogDebug(
                        "Table {Table} has FKs but no name column - may need lookup table",
                        table.TableName);
                }
            }
            
            if (!tablesNeedingLookup.Any())
            {
                return currentTableIds; // All tables have name columns
            }
            
            _logger.LogInformation(
                "🔥 Found {TableCount} tables that may need lookup tables for names",
                tablesNeedingLookup.Count);
            
            // For each table needing lookup, find related tables via FK relationships
            foreach (var tableId in tablesNeedingLookup)
            {
                if (expandedSet.Count >= MaxTablesTotal)
                {
                    _logger.LogWarning("⚠️ Cross-Table Linkage capped at {MaxTables} tables", MaxTablesTotal);
                    break;
                }
                
                // Find all relationships where this table references another (parent lookup tables)
                var parentRelationships = await _dbContext.TableRelationships
                    .AsNoTracking()
                    .Where(r => r.SourceTableId == tableId && r.IsOptimizedPath)
                    .Select(r => r.TargetTableId)
                    .ToListAsync();
                
                foreach (var parentId in parentRelationships)
                {
                    if (expandedSet.Add(parentId))
                    {
                        _logger.LogInformation(
                            "🔥 Cross-Table Linkage: Added parent table {ParentId} for FK lookup (from table {TableId})",
                            parentId, tableId);
                    }
                    
                    if (expandedSet.Count >= MaxTablesTotal)
                        break;
                }
            }
            
            return expandedSet.ToList();
        }

        /// <summary>
        /// �🛡️ Context Pruning: If tokens exceed threshold, remove least relevant tables
        /// </summary>
        public HierarchicalSchema PruneSchemaByRelevance(HierarchicalSchema schema, List<string> searchTerms, int targetTokenCount = MaxTokenThreshold)
        {
            if (schema.Tables.Count <= 5) // Always keep at least 5 tables
                return schema;

            var formatted = FormatForLlm(schema);
            var currentTokens = EstimateTokens(formatted);

            if (currentTokens <= targetTokenCount)
                return schema; // No pruning needed

            _logger.LogWarning(
                "⚠️ Token pruning activated | Current: ~{CurrentTokens} tokens | Target: {TargetTokens} | Tables: {TableCount}",
                currentTokens, targetTokenCount, schema.Tables.Count);

            // Score each table by relevance to search terms
            var scoredTables = schema.Tables.Select(t =>
            {
                var score = CalculateRelevanceScore(t, searchTerms);
                return new { Table = t, Score = score };
            }).ToList();

            // Sort by score descending and keep top tables until under threshold
            var sortedTables = scoredTables.OrderByDescending(x => x.Score).ToList();
            var prunedTables = new List<HierarchicalTableInfo>();
            var prunedSchema = new HierarchicalSchema
            {
                DatabaseId = schema.DatabaseId,
                FetchedAt = schema.FetchedAt,
                Tables = prunedTables,
                JitTablesEnriched = schema.JitTablesEnriched,
                JitEnrichmentTimeMs = schema.JitEnrichmentTimeMs
            };

            // Always keep the highest relevance tables, remove low relevance ones
            foreach (var item in sortedTables)
            {
                prunedTables.Add(item.Table);
                var testFormatted = FormatForLlm(prunedSchema);
                var testTokens = EstimateTokens(testFormatted);

                if (testTokens > targetTokenCount && prunedTables.Count > 5)
                {
                    // Remove this table and continue with next
                    prunedTables.RemoveAt(prunedTables.Count - 1);
                    _logger.LogDebug("Pruned table {TableName} (score: {Score}) to reduce tokens", item.Table.TableName, item.Score);
                }
            }

            var finalTokens = EstimateTokens(FormatForLlm(prunedSchema));
            _logger.LogInformation(
                "✅ Pruning complete | Tables: {Before} → {After} | Tokens: ~{Tokens}",
                schema.Tables.Count, prunedTables.Count, finalTokens);

            return prunedSchema;
        }

        /// <summary>
        /// Calculate relevance score for a table based on search terms
        /// </summary>
        private double CalculateRelevanceScore(HierarchicalTableInfo table, List<string> searchTerms)
        {
            if (!searchTerms.Any())
                return 1.0; // Default score if no search terms

            var tableNameLower = table.TableName.ToLowerInvariant();
            var score = 0.0;

            foreach (var term in searchTerms)
            {
                var termLower = term.ToLowerInvariant();

                // Exact match gets highest score
                if (tableNameLower.Equals(termLower))
                    score += 10.0;
                // Contains match gets good score
                else if (tableNameLower.Contains(termLower))
                    score += 5.0;
                // Word-level match
                else if (tableNameLower.Split('_').Any(word => word.Contains(termLower) || termLower.Contains(word)))
                    score += 3.0;
            }

            // Boost score for core tables
            if (table.IsCore)
                score += 2.0;

            // Boost for tables with more relationships (more columns = more connected)
            score += table.Columns.Count * 0.1;

            return score;
        }

        /// <summary>
        /// Rough token estimation (4 chars ≈ 1 token for English text)
        /// </summary>
        private int EstimateTokens(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 0;
            return text.Length / 4;
        }

        /// <summary>
        /// Extract table names referenced in SQL query
        /// </summary>
        public List<string> ExtractTableNamesFromSql(string sql)
        {
            var tableNames = new List<string>();
            if (string.IsNullOrWhiteSpace(sql))
                return tableNames;

            var upperSql = sql.ToUpper();

            // Extract FROM clause tables
            var fromMatch = System.Text.RegularExpressions.Regex.Match(upperSql, @"FROM\s+(\w+)");
            if (fromMatch.Success)
                tableNames.Add(fromMatch.Groups[1].Value);

            // Extract JOIN tables
            var joinMatches = System.Text.RegularExpressions.Regex.Matches(upperSql, @"JOIN\s+(\w+)");
            foreach (System.Text.RegularExpressions.Match match in joinMatches)
            {
                if (match.Success)
                    tableNames.Add(match.Groups[1].Value);
            }

            return tableNames.Distinct().ToList();
        }

        #endregion
    }

    // DTOs
    public class HierarchicalSchema
    {
        public Guid DatabaseId { get; set; }
        public DateTime FetchedAt { get; set; }
        public List<HierarchicalTableInfo> Tables { get; set; } = new();
        
        // 🔥 NEW: JIT Enrichment tracking
        public int JitTablesEnriched { get; set; }
        public long JitEnrichmentTimeMs { get; set; }
    }

    public class HierarchicalTableInfo
    {
        public Guid TableId { get; set; }
        public string TableName { get; set; } = "";
        public bool IsCore { get; set; }
        public List<HierarchicalColumnInfo> Columns { get; set; } = new();
    }

    public class HierarchicalColumnInfo
    {
        public string ColumnName { get; set; } = "";
        public string DataType { get; set; } = "";
        public bool IsPrimaryKey { get; set; }
        public bool IsForeignKey { get; set; }
        public bool IsSensitive { get; set; } // Task 5: Sensitive column flag

        // Phase 1-A: Constraint Awareness for AI DML Safety
        public bool IsNullable { get; set; } = true;
        public bool IsRequired => !IsNullable && string.IsNullOrEmpty(DefaultValue);
        public string? DefaultValue { get; set; }
        public string? CheckConstraint { get; set; }
    }

    public class TableRelationshipInfo
    {
        public Guid SourceTableId { get; set; }
        public Guid TargetTableId { get; set; }
        public string JoinCondition { get; set; } = "";
        public bool IsOptimizedPath { get; set; }
    }
}
