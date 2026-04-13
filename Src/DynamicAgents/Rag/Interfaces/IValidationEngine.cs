using System.Collections.Generic;
using System.Threading.Tasks;
using Wisc.Mind.Application.Services; // HierarchicalSchema

namespace Wisc.Mind.DynamicAgents.Rag.Interfaces
{
    public class ValidationError
    {
        public string Message { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // Syntax, Security, Schema
        public string Severity { get; set; } = "Error"; // Info, Warning, Error, Critical
        public int LineNumber { get; set; }
    }

    public class ValidationResult
    {
        public bool IsValid { get; set; }
        public List<ValidationError> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public string SuggestedFix { get; set; } = string.Empty;
    }

    public interface IValidationEngine
    {
        Task<ValidationResult> ValidateAsync(string sql,
                                              HierarchicalSchema schema,
                                              string dbType);

        // Phase 1-A: ActionIntent validation with DML safety checks
        Task<ValidationResult> ValidateActionAsync(string sql,
                                                    HierarchicalSchema schema,
                                                    string dbType,
                                                    string operationType); // INSERT, UPDATE, DELETE
    }
}
