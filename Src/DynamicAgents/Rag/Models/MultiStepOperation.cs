using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisc.Mind.DynamicAgents.Rag.Models
{
    /// <summary>
    /// Phase 2: Multi-Step Operation Model
    /// Represents a complex business operation consisting of multiple DML steps
    /// Example: Create Order + Deduct Inventory + Update Customer Balance
    /// </summary>
    public class MultiStepOperation
    {
        public MultiStepOperation()
        {
            OperationId = Guid.NewGuid();
            Steps = new List<OperationStepDefinition>();
            CompensationSteps = new List<CompensationStepDefinition>();
            CreatedAt = DateTime.UtcNow;
        }

        public MultiStepOperation(string name, string description, Guid userId) : this()
        {
            Name = name;
            Description = description;
            UserId = userId;
        }

        /// <summary>
        /// Unique operation identifier
        /// </summary>
        public Guid OperationId { get; set; }

        /// <summary>
        /// Human-readable operation name
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Detailed description of the business operation
        /// </summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// User initiating the operation
        /// </summary>
        public Guid UserId { get; set; }

        /// <summary>
        /// AI session that generated this operation
        /// </summary>
        public Guid? SessionId { get; set; }

        /// <summary>
        /// Target database identifier
        /// </summary>
        public Guid? TargetDatabaseId { get; set; }

        /// <summary>
        /// Connection string for the target database
        /// </summary>
        public string? ConnectionString { get; set; }

        /// <summary>
        /// Database type (SQLServer, Oracle, PostgreSQL)
        /// </summary>
        public string? DatabaseType { get; set; } = "SQLServer";

        /// <summary>
        /// Sequential steps to execute
        /// </summary>
        public List<OperationStepDefinition> Steps { get; set; }

        /// <summary>
        /// Compensation steps for rollback (executed in reverse order)
        /// </summary>
        public List<CompensationStepDefinition> CompensationSteps { get; set; }

        /// <summary>
        /// Operation creation timestamp
        /// </summary>
        public DateTime CreatedAt { get; set; }

        /// <summary>
        /// Operation priority (affects execution order if queued)
        /// </summary>
        public OperationPriority Priority { get; set; } = OperationPriority.Normal;

        /// <summary>
        /// Maximum time allowed for execution
        /// </summary>
        public TimeSpan? Timeout { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Whether to require explicit user confirmation before execution
        /// </summary>
        public bool RequiresConfirmation { get; set; } = true;

        /// <summary>
        /// Whether this is a dry-run (validation only, no actual execution)
        /// </summary>
        public bool IsDryRun { get; set; } = false;

        /// <summary>
        /// Validation rules specific to this operation
        /// </summary>
        public List<ValidationRule> ValidationRules { get; set; } = new();

        /// <summary>
        /// Business context for audit trail
        /// </summary>
        public Dictionary<string, string>? BusinessContext { get; set; }

        /// <summary>
        /// Add a new step to the operation
        /// </summary>
        public void AddStep(string sql, string description, Dictionary<string, object>? parameters = null)
        {
            Steps.Add(new OperationStepDefinition
            {
                StepNumber = Steps.Count + 1,
                Sql = sql,
                Description = description,
                Parameters = parameters,
                DependsOn = Steps.Any() ? new List<int> { Steps.Count } : null
            });
        }

        /// <summary>
        /// Add a compensation step for rollback
        /// </summary>
        public void AddCompensation(string sql, string description, int forStepNumber)
        {
            CompensationSteps.Add(new CompensationStepDefinition
            {
                StepNumber = CompensationSteps.Count + 1,
                ForOriginalStep = forStepNumber,
                Sql = sql,
                Description = description
            });
        }

        /// <summary>
        /// Validate the operation structure
        /// </summary>
        public ValidationResult Validate()
        {
            var errors = new List<string>();

            if (string.IsNullOrWhiteSpace(Name))
                errors.Add("Operation name is required");

            if (!Steps.Any())
                errors.Add("At least one step is required");

            // Check for step number continuity
            var expectedStepNumbers = Enumerable.Range(1, Steps.Count).ToList();
            var actualStepNumbers = Steps.Select(s => s.StepNumber).OrderBy(n => n).ToList();

            if (!expectedStepNumbers.SequenceEqual(actualStepNumbers))
                errors.Add("Step numbers must be sequential starting from 1");

            // Validate dependencies exist
            foreach (var step in Steps.Where(s => s.DependsOn?.Any() == true))
            {
                foreach (var dep in step.DependsOn)
                {
                    if (!Steps.Any(s => s.StepNumber == dep))
                        errors.Add($"Step {step.StepNumber} depends on non-existent step {dep}");
                }
            }

            return new ValidationResult
            {
                IsValid = !errors.Any(),
                Errors = errors
            };
        }

        /// <summary>
        /// Calculate total estimated impact (for user confirmation)
        /// </summary>
        public OperationImpact GetEstimatedImpact()
        {
            return new OperationImpact
            {
                StepCount = Steps.Count,
                TablesAffected = Steps.SelectMany(s => ExtractTableNames(s.Sql)).Distinct().ToList(),
                HasInsert = Steps.Any(s => IsDmlType(s.Sql, "INSERT")),
                HasUpdate = Steps.Any(s => IsDmlType(s.Sql, "UPDATE")),
                HasDelete = Steps.Any(s => IsDmlType(s.Sql, "DELETE")),
                RiskLevel = CalculateRiskLevel()
            };
        }

        private List<string> ExtractTableNames(string sql)
        {
            var tables = new List<string>();
            var upperSql = sql.ToUpper();

            // Extract from INSERT INTO Table
            if (upperSql.Contains("INSERT INTO"))
            {
                var match = System.Text.RegularExpressions.Regex.Match(sql, @"INSERT\s+INTO\s+(\w+)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (match.Success) tables.Add(match.Groups[1].Value);
            }

            // Extract from UPDATE Table
            if (upperSql.Contains("UPDATE"))
            {
                var match = System.Text.RegularExpressions.Regex.Match(sql, @"UPDATE\s+(\w+)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (match.Success) tables.Add(match.Groups[1].Value);
            }

            // Extract from DELETE FROM Table
            if (upperSql.Contains("DELETE FROM"))
            {
                var match = System.Text.RegularExpressions.Regex.Match(sql, @"DELETE\s+FROM\s+(\w+)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (match.Success) tables.Add(match.Groups[1].Value);
            }

            return tables.Distinct().ToList();
        }

        private bool IsDmlType(string sql, string type)
        {
            return sql.Trim().ToUpper().StartsWith(type);
        }

        private RiskLevel CalculateRiskLevel()
        {
            var hasDelete = Steps.Any(s => IsDmlType(s.Sql, "DELETE"));
            var hasUpdateWithoutWhere = Steps.Any(s =>
                IsDmlType(s.Sql, "UPDATE") &&
                !System.Text.RegularExpressions.Regex.IsMatch(s.Sql, @"\bWHERE\b",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase));

            if (hasUpdateWithoutWhere) return RiskLevel.Critical;
            if (hasDelete) return RiskLevel.High;
            if (Steps.Count > 3) return RiskLevel.Medium;
            return RiskLevel.Low;
        }
    }

    /// <summary>
    /// Definition of a single operation step
    /// </summary>
    public class OperationStepDefinition
    {
        public int StepNumber { get; set; }
        public string Sql { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public Dictionary<string, object>? Parameters { get; set; }

        /// <summary>
        /// Step numbers that must complete successfully before this step executes
        /// </summary>
        public List<int>? DependsOn { get; set; }

        /// <summary>
        /// Whether this step is optional (failure doesn't trigger rollback)
        /// </summary>
        public bool IsOptional { get; set; } = false;

        /// <summary>
        /// Maximum retries for transient failures
        /// </summary>
        public int MaxRetries { get; set; } = 0;

        /// <summary>
        /// Custom validation SQL to run before executing this step
        /// </summary>
        public string? PreValidationSql { get; set; }

        /// <summary>
        /// Expected result from pre-validation
        /// </summary>
        public object? PreValidationExpectedResult { get; set; }
    }

    /// <summary>
    /// Definition of a compensation step for rollback
    /// </summary>
    public class CompensationStepDefinition
    {
        public int StepNumber { get; set; }
        public int ForOriginalStep { get; set; }
        public string Sql { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public Dictionary<string, object>? Parameters { get; set; }

        /// <summary>
        /// Whether compensation is critical (failure stops the rollback process)
        /// </summary>
        public bool IsCritical { get; set; } = true;
    }

    /// <summary>
    /// Operation priority levels
    /// </summary>
    public enum OperationPriority
    {
        Low = 0,
        Normal = 1,
        High = 2,
        Critical = 3
    }

    /// <summary>
    /// Risk level for operations
    /// </summary>
    public enum RiskLevel
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Critical = 3
    }

    /// <summary>
    /// Validation result for operation structure
    /// </summary>
    public class ValidationResult
    {
        public bool IsValid { get; set; }
        public List<string> Errors { get; set; } = new();
    }

    /// <summary>
    /// Estimated impact of operation execution
    /// </summary>
    public class OperationImpact
    {
        public int StepCount { get; set; }
        public List<string> TablesAffected { get; set; } = new();
        public bool HasInsert { get; set; }
        public bool HasUpdate { get; set; }
        public bool HasDelete { get; set; }
        public RiskLevel RiskLevel { get; set; }

        public string RiskDescription => RiskLevel switch
        {
            RiskLevel.Critical => "⚠️ CRITICAL: Contains dangerous operations (UPDATE without WHERE)",
            RiskLevel.High => "⚠️ HIGH: Contains DELETE operations",
            RiskLevel.Medium => "⚡ MEDIUM: Multi-step operation",
            RiskLevel.Low => "✅ LOW: Simple operation",
            _ => "Unknown"
        };
    }

    /// <summary>
    /// Custom validation rule for operations
    /// </summary>
    public class ValidationRule
    {
        public string RuleName { get; set; } = string.Empty;
        public string ValidationSql { get; set; } = string.Empty;
        public object ExpectedResult { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
    }
}
