using System.Collections.Generic;
using System.Threading.Tasks;
using Wisc.Mind.DynamicAgents.LLM; // For IntentClassificationResult
using Wisc.Mind.Application.Services; // For HierarchicalSchema
using Wisc.Mind.Domain.Entities;

namespace Wisc.Mind.DynamicAgents.Rag.Interfaces
{
    /// <summary>
    /// Builds database-aware context prompts with dialect-specific rules
    /// Task 1: Now accepts external business rules for domain-agnostic processing
    /// </summary>
    public interface IMetadataContextBuilder
    {
        /// <summary>
        /// Build context with hardcoded/default rules (backward compatibility)
        /// </summary>
        string BuildContext(IntentClassificationResult intent, 
                           HierarchicalSchema schema, 
                           string dbType); // e.g. "SQLServer", "Oracle"

        /// <summary>
        /// Build context with externally provided business rules (Task 1: Domain decoupling)
        /// </summary>
        string BuildContext(IntentClassificationResult intent, 
                           HierarchicalSchema schema, 
                           string dbType,
                           IReadOnlyList<IntentBusinessRule> businessRules);

        /// <summary>
        /// Build context with pre-formatted business rules text
        /// </summary>
        string BuildContext(IntentClassificationResult intent,
                           HierarchicalSchema schema,
                           string dbType,
                           string formattedRules);
    }
}
