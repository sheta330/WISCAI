using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Infrastructure.Data;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.DynamicAgents.Rag.Interfaces;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// Business Rule Provider - Dynamic rules injection for RAG engine
    /// Task 1: Decouple business logic from core engine
    /// </summary>
    public class BusinessRuleProvider : IBusinessRuleProvider
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly ILogger<BusinessRuleProvider> _logger;

        public BusinessRuleProvider(
            WiscMindDbContext dbContext,
            ILogger<BusinessRuleProvider> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }

        /// <summary>
        /// Get all active business rules for a specific intent from database
        /// </summary>
        public async Task<IReadOnlyList<IntentBusinessRule>> GetRulesForIntentAsync(
            string intentName, 
            Guid? databaseId = null)
        {
            var query = _dbContext.IntentBusinessRules
                .AsNoTracking()
                .Where(r => r.IntentName.ToUpper() == intentName.ToUpper() && r.IsActive);

            if (databaseId.HasValue)
            {
                // Get global rules (no database specified) + tenant-specific rules
                query = query.Where(r => r.DatabaseId == null || r.DatabaseId == databaseId.Value);
            }
            else
            {
                // Only global rules
                query = query.Where(r => r.DatabaseId == null);
            }

            var rules = await query
                .OrderBy(r => r.Priority)
                .ThenBy(r => r.CreatedAt)
                .ToListAsync();

            _logger.LogDebug(
                "Retrieved {Count} rules for intent '{Intent}' (DatabaseId: {DatabaseId})",
                rules.Count, intentName, databaseId);

            return rules;
        }

        /// <summary>
        /// Get formatted business rules text for LLM context injection
        /// </summary>
        public async Task<string> GetFormattedRulesAsync(
            string intentName, 
            Guid? databaseId = null)
        {
            var rules = await GetRulesForIntentAsync(intentName, databaseId);

            if (!rules.Any())
            {
                return "=== BUSINESS RULES ===\nNo specific rules for this intent type.";
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== BUSINESS RULES ===");
            
            foreach (var rule in rules)
            {
                sb.AppendLine($"- {rule.RuleDescription}");
                
                // Optionally include table/column context if present
                if (!string.IsNullOrEmpty(rule.TableContext))
                {
                    sb.AppendLine($"  [Tables: {rule.TableContext}]");
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Check if any rules exist for the given intent
        /// </summary>
        public async Task<bool> HasRulesForIntentAsync(
            string intentName, 
            Guid? databaseId = null)
        {
            var query = _dbContext.IntentBusinessRules
                .AsNoTracking()
                .Where(r => r.IntentName.ToUpper() == intentName.ToUpper() && r.IsActive);

            if (databaseId.HasValue)
            {
                query = query.Where(r => r.DatabaseId == null || r.DatabaseId == databaseId.Value);
            }
            else
            {
                query = query.Where(r => r.DatabaseId == null);
            }

            return await query.AnyAsync();
        }
    }
}
