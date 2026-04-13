using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.DynamicAgents.Semantic
{
    /// <summary>
    /// نظام الإثراء الدلالي - يقرأ سكيما قاعدة البيانات ويستخرج الأعمدة ذات الصلة
    /// </summary>
    public class SchemaSemanticEnricher
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly ILogger<SchemaSemanticEnricher> _logger;

        public SchemaSemanticEnricher(WiscMindDbContext dbContext, ILogger<SchemaSemanticEnricher> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }

        /// <summary>
        /// إثراء الوكيل بالأعمدة الفعلية من قاعدة البيانات
        /// </summary>
        public async Task<AgentSemanticProfile> EnrichAgentAsync(string agentType, List<string> keywords)
        {
            _logger.LogInformation("🔍 Enriching agent {AgentType} with real schema columns", agentType);

            var profile = new AgentSemanticProfile
            {
                AgentType = agentType,
                Keywords = keywords,
                DiscoveredTables = new List<TableSemanticInfo>(),
                DiscoveredColumns = new List<ColumnSemanticInfo>()
            };

            // البحث عن الجداول المرتبطة بالكلمات المفتاحية
            var tables = await _dbContext.DatabaseTables
                .Include(t => t.Columns)
                .Where(t => t.IsCore || keywords.Any(k => 
                    EF.Functions.ILike(t.TableName, $"%{k}%") || 
                    EF.Functions.ILike(t.TableDescription ?? "", $"%{k}%")))
                .Take(10)
                .ToListAsync();

            foreach (var table in tables)
            {
                var tableInfo = new TableSemanticInfo
                {
                    TableName = table.TableName,
                    TableId = table.Id,
                    IsCore = table.IsCore,
                    Description = table.TableDescription,
                    RelevanceScore = CalculateTableRelevance(table, keywords),
                    Columns = table.Columns.Select(c => new ColumnSemanticInfo
                    {
                        ColumnName = c.ColumnName,
                        DataType = c.DataType,
                        IsPrimaryKey = c.IsPrimaryKey,
                        IsForeignKey = c.IsForeignKey,
                        IsSensitive = c.IsSensitive,
                        Description = c.ColumnDescription,
                        RelevanceScore = CalculateColumnRelevance(c, keywords)
                    }).OrderByDescending(c => c.RelevanceScore).ToList()
                };

                profile.DiscoveredTables.Add(tableInfo);
                profile.DiscoveredColumns.AddRange(tableInfo.Columns.Where(c => c.RelevanceScore > 0.3));
            }

            // ترتيب حسب الصلة
            profile.DiscoveredTables = profile.DiscoveredTables
                .OrderByDescending(t => t.RelevanceScore)
                .Take(5)
                .ToList();

            _logger.LogInformation("✅ Enriched {AgentType} with {Tables} tables, {Columns} columns",
                agentType, profile.DiscoveredTables.Count, profile.DiscoveredColumns.Count);

            return profile;
        }

        /// <summary>
        /// الحصول على الأعمدة الأكثر صلة للكلمات المفتاحية
        /// </summary>
        public async Task<List<ColumnSemanticInfo>> GetRelevantColumnsAsync(List<string> keywords, int maxResults = 20)
        {
            var allColumns = await _dbContext.TableColumns
                .Include(c => c.Table)
                .Where(c => !c.IsSensitive) // Exclude sensitive
                .ToListAsync();

            var scored = allColumns.Select(c => new ColumnSemanticInfo
            {
                TableName = c.Table.TableName,
                ColumnName = c.ColumnName,
                DataType = c.DataType,
                IsPrimaryKey = c.IsPrimaryKey,
                IsForeignKey = c.IsForeignKey,
                RelevanceScore = CalculateColumnRelevance(c, keywords)
            })
            .Where(c => c.RelevanceScore > 0.2)
            .OrderByDescending(c => c.RelevanceScore)
            .Take(maxResults)
            .ToList();

            return scored;
        }

        /// <summary>
        /// البحث الدلالي عن جدول بالاسم العربي أو التقني
        /// </summary>
        public async Task<TableSemanticInfo> FindTableBySemanticSearchAsync(string query)
        {
            var keywords = query.ToLower().Split(' ');

            var tables = await _dbContext.DatabaseTables
                .Include(t => t.Columns)
                .ToListAsync();

            var bestMatch = tables
                .Select(t => new
                {
                    Table = t,
                    Score = CalculateTableRelevance(t, keywords.ToList())
                })
                .OrderByDescending(x => x.Score)
                .FirstOrDefault();

            if (bestMatch?.Score < 0.3)
                return null;

            return new TableSemanticInfo
            {
                TableName = bestMatch.Table.TableName,
                TableId = bestMatch.Table.Id,
                Description = bestMatch.Table.TableDescription,
                RelevanceScore = bestMatch.Score,
                Columns = bestMatch.Table.Columns.Select(c => new ColumnSemanticInfo
                {
                    ColumnName = c.ColumnName,
                    DataType = c.DataType
                }).ToList()
            };
        }

        private double CalculateTableRelevance(DatabaseTable table, List<string> keywords)
        {
            double score = 0;
            var tableName = table.TableName?.ToLower() ?? "";
            var tableDesc = table.TableDescription?.ToLower() ?? "";

            foreach (var keyword in keywords)
            {
                var kw = keyword.ToLower();

                // Exact match
                if (tableName == kw) score += 1.0;
                else if (tableName.Contains(kw)) score += 0.7;

                // Description match
                if (tableDesc.Contains(kw)) score += 0.5;
            }

            // Bonus for core tables
            if (table.IsCore) score += 0.3;

            return Math.Min(1.0, score);
        }

        private double CalculateColumnRelevance(TableColumn column, List<string> keywords)
        {
            double score = 0;
            var colName = column.ColumnName?.ToLower() ?? "";
            var colDesc = column.ColumnDescription?.ToLower() ?? "";

            foreach (var keyword in keywords)
            {
                var kw = keyword.ToLower();

                // Common financial/ERP column patterns
                var financialPatterns = new Dictionary<string, List<string>>
                {
                    { "amount", new() { "amount", "total", "grand", "subtotal", "price", "cost", "value", "credit", "debit" } },
                    { "contact", new() { "contact", "customer", "client", "person", "name" } },
                    { "transaction", new() { "transaction", "trans", "ledger", "entry", "document" } },
                    { "date", new() { "date", "time", "created", "updated", "due" } },
                    { "loan", new() { "loan", "advance", "principal", "interest", "installment" } }
                };

                foreach (var pattern in financialPatterns)
                {
                    if (pattern.Value.Contains(kw) && pattern.Value.Any(p => colName.Contains(p)))
                    {
                        score += 0.8;
                    }
                }

                if (colName == kw) score += 1.0;
                else if (colName.Contains(kw)) score += 0.6;
                if (colDesc?.Contains(kw) == true) score += 0.4;
            }

            // PK/FK bonus
            if (column.IsPrimaryKey) score += 0.2;
            if (column.IsForeignKey) score += 0.15;

            return Math.Min(1.0, score);
        }
    }

    /// <summary>
    /// الملف الدلالي للوكيل
    /// </summary>
    public class AgentSemanticProfile
    {
        public string AgentType { get; set; }
        public List<string> Keywords { get; set; } = new();
        public List<TableSemanticInfo> DiscoveredTables { get; set; } = new();
        public List<ColumnSemanticInfo> DiscoveredColumns { get; set; } = new();

        /// <summary>
        /// توليد وصف للـ Schema للاستخدام في الـ Prompt
        /// </summary>
        public string GenerateSchemaDescription()
        {
            var sb = new System.Text.StringBuilder();

            sb.AppendLine("=== RELEVANT DATABASE TABLES ===");
            foreach (var table in DiscoveredTables)
            {
                sb.AppendLine($"\nTable: {table.TableName}");
                if (!string.IsNullOrEmpty(table.Description))
                    sb.AppendLine($"  Description: {table.Description}");

                sb.AppendLine("  Key Columns:");
                foreach (var col in table.Columns.Where(c => c.RelevanceScore > 0.5).Take(10))
                {
                    var flags = new List<string>();
                    if (col.IsPrimaryKey) flags.Add("PK");
                    if (col.IsForeignKey) flags.Add("FK");

                    sb.AppendLine($"    - {col.ColumnName} ({col.DataType}) {string.Join(", ", flags)}");
                }
            }

            return sb.ToString();
        }
    }

    public class TableSemanticInfo
    {
        public string TableName { get; set; }
        public Guid TableId { get; set; }
        public string Description { get; set; }
        public bool IsCore { get; set; }
        public double RelevanceScore { get; set; }
        public List<ColumnSemanticInfo> Columns { get; set; } = new();
    }

    public class ColumnSemanticInfo
    {
        public string TableName { get; set; }
        public string ColumnName { get; set; }
        public string DataType { get; set; }
        public bool IsPrimaryKey { get; set; }
        public bool IsForeignKey { get; set; }
        public bool IsSensitive { get; set; }
        public string Description { get; set; }
        public double RelevanceScore { get; set; }
    }
}
