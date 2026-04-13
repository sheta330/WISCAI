using System;
using System.Threading;
using System.Threading.Tasks;
using WISC.Security.RLS;
using WISC.Data.Audit;
using WISC.AI.Mind;

namespace WISC.FullStack.SDK
{
    /// <summary>
    /// WISC.FullStack.SDK - Master Orchestrator
    /// Single-line execution for frontend developers
    /// Depends on: WISC.Security.RLS, WISC.Data.Audit, WISC.AI.Mind
    /// </summary>

    // ═════════════════════════════════════════════════════════════════
    // 1. MASTER ORCHESTRATOR - The ONE function frontend devs need
    // ═════════════════════════════════════════════════════════════════
    public interface ISdkOrchestrator
    {
        /// <summary>
        /// 🎯 THE SINGLE-LINE FUNCTION
        /// Execute a voice/natural language command with full security and audit
        /// </summary>
        Task<VoiceCommandResult> ExecuteVoiceCommandAsync(
            string prompt,
            string connectionString,
            IUserContext userContext,
            VoiceCommandOptions? options = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Execute with explicit schema (no DB schema discovery)
        /// </summary>
        Task<VoiceCommandResult> ExecuteVoiceCommandWithSchemaAsync(
            string prompt,
            string rawSchemaJson,
            string connectionString,
            IUserContext userContext,
            VoiceCommandOptions? options = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Dry run - preview what would happen
        /// </summary>
        Task<VoiceCommandPreview> PreviewVoiceCommandAsync(
            string prompt,
            string connectionString,
            IUserContext userContext,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Batch execute multiple commands
        /// </summary>
        Task<BatchVoiceCommandResult> ExecuteBatchAsync(
            IReadOnlyList<string> prompts,
            string connectionString,
            IUserContext userContext,
            BatchOptions? options = null,
            CancellationToken cancellationToken = default);
    }

    // ═════════════════════════════════════════════════════════════════
    // 2. BUILDER PATTERN - Step-by-step construction for complex scenarios
    // ═════════════════════════════════════════════════════════════════
    public interface IVoiceCommandBuilder
    {
        /// <summary>
        /// Start building a voice command
        /// </summary>
        IVoiceCommandBuilder WithPrompt(string prompt);

        /// <summary>
        /// Set connection string
        /// </summary>
        IVoiceCommandBuilder WithConnection(string connectionString);

        /// <summary>
        /// Set user context (provides TenantId, Roles, etc.)
        /// </summary>
        IVoiceCommandBuilder WithUser(IUserContext userContext);

        /// <summary>
        /// Provide explicit schema instead of auto-discovery
        /// </summary>
        IVoiceCommandBuilder WithSchema(string rawSchemaJson);

        /// <summary>
        /// Override RLS behavior
        /// </summary>
        IVoiceCommandBuilder WithRlsOverride(bool skipRls, Guid? explicitTenantId = null);

        /// <summary>
        /// Override audit behavior
        /// </summary>
        IVoiceCommandBuilder WithAuditOverride(bool skipAudit);

        /// <summary>
        /// Add execution constraints
        /// </summary>
        IVoiceCommandBuilder WithConstraints(ExecutionConstraints constraints);

        /// <summary>
        /// Build and execute
        /// </summary>
        Task<VoiceCommandResult> ExecuteAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Build and preview (dry run)
        /// </summary>
        Task<VoiceCommandPreview> PreviewAsync(CancellationToken cancellationToken = default);
    }

    // ═════════════════════════════════════════════════════════════════
    // 3. RESULT HANDLER - Process results with utilities
    // ═════════════════════════════════════════════════════════════════
    public interface IResultHandler
    {
        /// <summary>
        /// Convert result to JSON for API response
        /// </summary>
        string ToJson(VoiceCommandResult result);

        /// <summary>
        /// Convert to simple object (for frontend binding)
        /// </summary>
        SimpleResult Simplify(VoiceCommandResult result);

        /// <summary>
        /// Extract just the data rows
        /// </summary>
        IReadOnlyList<Dictionary<string, object>> ExtractData(VoiceCommandResult result);

        /// <summary>
        /// Check if result needs user confirmation
        /// </summary>
        bool RequiresConfirmation(VoiceCommandResult result);

        /// <summary>
        /// Format for display/logging
        /// </summary>
        string FormatForDisplay(VoiceCommandResult result);
    }

    // ═════════════════════════════════════════════════════════════════
    // 4. SDK INITIALIZER - One-time setup for the SDK
    // ═════════════════════════════════════════════════════════════════
    public interface ISdkInitializer
    {
        /// <summary>
        /// Initialize with just connection string (minimal setup)
        /// </summary>
        Task<ISdkOrchestrator> InitializeAsync(string connectionString);

        /// <summary>
        /// Initialize with custom configuration
        /// </summary>
        Task<ISdkOrchestrator> InitializeAsync(SdkConfiguration configuration);

        /// <summary>
        /// Validate that SDK is properly configured
        /// </summary>
        Task<InitializationStatus> ValidateAsync();
    }

    // ═════════════════════════════════════════════════════════════════
    // DATA MODELS
    // ═════════════════════════════════════════════════════════════════
    public class VoiceCommandResult
    {
        public bool Success { get; set; }
        public bool Executed { get; set; } // True if SQL was actually run
        public string GeneratedSql { get; set; } = "";
        public string SecuredSql { get; set; } = ""; // SQL with RLS applied
        public string? Explanation { get; set; }
        public IReadOnlyList<Dictionary<string, object>>? Data { get; set; }
        public int? AffectedRows { get; set; }

        // Security context
        public SecurityContext Security { get; set; } = new();

        // Audit context
        public AuditContext Audit { get; set; } = new();

        // Error information
        public string? ErrorMessage { get; set; }
        public string? ErrorCode { get; set; }

        // Performance
        public long TotalTimeMs { get; set; }
        public TimingBreakdown Timings { get; set; } = new();
    }

    public class VoiceCommandPreview
    {
        public string GeneratedSql { get; set; } = "";
        public string SecuredSql { get; set; } = "";
        public string DetectedIntent { get; set; } = "";
        public IReadOnlyList<string> ReferencedTables { get; set; } = Array.Empty<string>();
        public bool WouldExecute { get; set; }
        public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();
        public RiskAssessment Risk { get; set; } = new();
        public string? Explanation { get; set; }
    }

    public class BatchVoiceCommandResult
    {
        public bool AllSucceeded { get; set; }
        public int SuccessCount { get; set; }
        public int FailureCount { get; set; }
        public IReadOnlyList<VoiceCommandResult> Results { get; set; } = Array.Empty<VoiceCommandResult>();
        public IReadOnlyList<int> FailedIndices { get; set; } = Array.Empty<int>();
        public long TotalTimeMs { get; set; }
    }

    public class SecurityContext
    {
        public bool RlsApplied { get; set; }
        public Guid? TenantId { get; set; }
        public IReadOnlyList<string> ProtectedTables { get; set; } = Array.Empty<string>();
        public bool CanBypassRls { get; set; }
    }

    public class AuditContext
    {
        public Guid AuditLogId { get; set; }
        public bool AuditWritten { get; set; }
        public string? AuditWarning { get; set; }
    }

    public class TimingBreakdown
    {
        public long SqlGenerationMs { get; set; }
        public long RlsApplicationMs { get; set; }
        public long ValidationMs { get; set; }
        public long ExecutionMs { get; set; }
        public long AuditWriteMs { get; set; }
    }

    public class RiskAssessment
    {
        public RiskLevel Level { get; set; }
        public IReadOnlyList<string> Risks { get; set; } = Array.Empty<string>();
        public bool RequiresConfirmation { get; set; }
        public string? RecommendedAction { get; set; }
    }

    public class SimpleResult
    {
        public bool Ok { get; set; }
        public string Sql { get; set; } = "";
        public object? Data { get; set; }
        public string? Error { get; set; }
    }

    public class VoiceCommandOptions
    {
        public bool DryRun { get; set; } = false;
        public bool SkipRls { get; set; } = false;
        public bool SkipAudit { get; set; } = false;
        public bool AllowWriteOperations { get; set; } = true;
        public int? MaxRows { get; set; }
        public int? CommandTimeoutSeconds { get; set; }
        public bool RequireConfirmationForDangerous { get; set; } = true;
    }

    public class BatchOptions
    {
        public bool StopOnFirstError { get; set; } = true;
        public bool Atomic { get; set; } = false; // If true, all succeed or all rollback
        public int? MaxParallelism { get; set; } = 1;
    }

    public class ExecutionConstraints
    {
        public IReadOnlyList<string>? AllowedTables { get; set; }
        public IReadOnlyList<string>? ForbiddenOperations { get; set; }
        public int? MaxRowsToReturn { get; set; }
        public bool RequireExactTableMatch { get; set; } = false;
    }

    public class SdkConfiguration
    {
        public string ConnectionString { get; set; } = "";
        public string? LlmProvider { get; set; } // OpenAI, Azure, etc.
        public string? LlmApiKey { get; set; }
        public string? DefaultSchemaJson { get; set; }
        public RlsConfiguration Rls { get; set; } = new();
        public AuditConfiguration Audit { get; set; } = new();
    }

    public class RlsConfiguration
    {
        public string TenantColumnName { get; set; } = "TenantId";
        public IReadOnlyList<string> BypassRoles { get; set; } = new[] { "SystemAdmin", "RLS_Bypass" };
        public bool FailClosed { get; set; } = true;
    }

    public class AuditConfiguration
    {
        public bool Enabled { get; set; } = true;
        public bool StoreRawSql { get; set; } = true;
        public int MaxRetries { get; set; } = 5;
    }

    public class InitializationStatus
    {
        public bool IsValid { get; set; }
        public IReadOnlyList<string> Errors { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();
        public string? AiProviderStatus { get; set; }
        public string? DatabaseStatus { get; set; }
        public string? RlsStatus { get; set; }
        public string? AuditStatus { get; set; }
    }

    // Re-export from dependent packages for convenience
    public interface IUserContext : WISC.Security.RLS.IUserContext { }
    public enum RiskLevel { None, Low, Medium, High, Critical }
}
