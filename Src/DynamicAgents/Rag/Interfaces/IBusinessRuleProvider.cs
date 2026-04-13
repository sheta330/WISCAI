using System.Collections.Generic;
using System.Threading.Tasks;
using Wisc.Mind.Domain.Entities;

namespace Wisc.Mind.DynamicAgents.Rag.Interfaces
{
    /// <summary>
    /// Provides business rules dynamically based on intent
    /// Decouples domain-specific rules from the core RAG engine
    /// </summary>
    public interface IBusinessRuleProvider
    {
        /// <summary>
        /// Get all active business rules for a specific intent
        /// </summary>
        /// <param name="intentName">The detected intent (e.g., "SALE", "QUERY")</param>
        /// <param name="databaseId">Optional database context for multi-tenant filtering</param>
        /// <returns>List of rules applicable to this intent</returns>
        Task<IReadOnlyList<IntentBusinessRule>> GetRulesForIntentAsync(
            string intentName, 
            Guid? databaseId = null);

        /// <summary>
        /// Get formatted business rules text for LLM context injection
        /// </summary>
        /// <param name="intentName">The detected intent</param>
        /// <param name="databaseId">Optional database context</param>
        /// <returns>Formatted rules string ready for context</returns>
        Task<string> GetFormattedRulesAsync(
            string intentName, 
            Guid? databaseId = null);

        /// <summary>
        /// Check if any rules exist for the given intent
        /// </summary>
        Task<bool> HasRulesForIntentAsync(
            string intentName, 
            Guid? databaseId = null);
    }
}
