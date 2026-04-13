using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisc.Mind.Models
{
    /// <summary>
    /// Phase 3-4: AI Permission Matrix
    /// Defines per-database, per-user, and per-table permission boundaries
    /// Ensures AI operates within strict security constraints
    /// </summary>
    public class AiPermissionMatrix
    {
        public AiPermissionMatrix()
        {
            Id = Guid.NewGuid();
            CreatedAt = DateTime.UtcNow;
            DatabasePermissions = new List<DatabasePermission>();
            UserOverrides = new List<UserPermissionOverride>();
        }

        /// <summary>
        /// Unique identifier for this permission matrix
        /// </summary>
        public Guid Id { get; set; }

        /// <summary>
        /// Matrix name (e.g., "Production ERP", "Staging HR")
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Matrix description
        /// </summary>
        public string? Description { get; set; }

        /// <summary>
        /// Whether this matrix is active
        /// </summary>
        public bool IsActive { get; set; } = true;

        /// <summary>
        /// Default permission level for new databases
        /// </summary>
        public AiOperationPermission DefaultPermission { get; set; } = AiOperationPermission.ReadOnly;

        /// <summary>
        /// Per-database permissions
        /// </summary>
        public List<DatabasePermission> DatabasePermissions { get; set; }

        /// <summary>
        /// Per-user overrides (takes precedence)
        /// </summary>
        public List<UserPermissionOverride> UserOverrides { get; set; }

        /// <summary>
        /// Creation timestamp
        /// </summary>
        public DateTime CreatedAt { get; set; }

        /// <summary>
        /// Last updated timestamp
        /// </summary>
        public DateTime? UpdatedAt { get; set; }

        /// <summary>
        /// Check if operation is permitted for database
        /// </summary>
        public PermissionCheckResult CheckPermission(
            Guid databaseId,
            Guid userId,
            string operationType,
            string? tableName = null)
        {
            // 1. Check user override first (highest priority)
            var userOverride = UserOverrides
                .FirstOrDefault(u => u.UserId == userId && u.DatabaseId == databaseId);

            if (userOverride != null)
            {
                return EvaluatePermission(userOverride.Permission, operationType, tableName, userOverride.TableRestrictions);
            }

            // 2. Check database-specific permission
            var dbPermission = DatabasePermissions
                .FirstOrDefault(d => d.DatabaseId == databaseId);

            if (dbPermission != null)
            {
                return EvaluatePermission(dbPermission.Permission, operationType, tableName, dbPermission.TableRestrictions);
            }

            // 3. Fall back to default
            return EvaluatePermission(DefaultPermission, operationType, tableName, null);
        }

        private PermissionCheckResult EvaluatePermission(
            AiOperationPermission permission,
            string operationType,
            string? tableName,
            List<TableRestriction>? tableRestrictions)
        {
            var upperOperation = operationType.ToUpper();

            // Check operation type against permission level
            bool operationAllowed = permission switch
            {
                AiOperationPermission.None => false,
                AiOperationPermission.ReadOnly => upperOperation == "SELECT",
                AiOperationPermission.Write => upperOperation == "SELECT" || upperOperation == "INSERT" || upperOperation == "UPDATE",
                AiOperationPermission.Full => true, // All operations including DELETE
                _ => false
            };

            if (!operationAllowed)
            {
                return new PermissionCheckResult
                {
                    Allowed = false,
                    Reason = $"Operation '{operationType}' not allowed under permission level '{permission}'"
                };
            }

            // Check table restrictions
            if (!string.IsNullOrEmpty(tableName) && tableRestrictions?.Any() == true)
            {
                var restriction = tableRestrictions
                    .FirstOrDefault(t => t.TableName.Equals(tableName, StringComparison.OrdinalIgnoreCase));

                if (restriction != null)
                {
                    bool tableOperationAllowed = restriction.AllowedOperations.Any(
                        op => op.Equals(operationType, StringComparison.OrdinalIgnoreCase));

                    if (!tableOperationAllowed)
                    {
                        return new PermissionCheckResult
                        {
                            Allowed = false,
                            Reason = $"Operation '{operationType}' not allowed on table '{tableName}'"
                        };
                    }
                }
            }

            return new PermissionCheckResult { Allowed = true };
        }
    }

    /// <summary>
    /// Permission levels for AI operations
    /// </summary>
    public enum AiOperationPermission
    {
        None = 0,       // No access
        ReadOnly = 1,   // SELECT only
        Write = 2,      // SELECT, INSERT, UPDATE (no DELETE)
        Full = 3        // All operations including DELETE
    }

    /// <summary>
    /// Database-specific permission configuration
    /// </summary>
    public class DatabasePermission
    {
        public Guid DatabaseId { get; set; }
        public string DatabaseName { get; set; } = string.Empty;
        public AiOperationPermission Permission { get; set; } = AiOperationPermission.ReadOnly;
        public List<TableRestriction> TableRestrictions { get; set; } = new();
        public bool RequireDryRunBeforeWrite { get; set; } = true;
        public bool RequireConfirmationForDelete { get; set; } = true;
    }

    /// <summary>
    /// Per-table operation restrictions
    /// </summary>
    public class TableRestriction
    {
        public string TableName { get; set; } = string.Empty;
        public List<string> AllowedOperations { get; set; } = new() { "SELECT" };
        public List<string> ForbiddenOperations { get; set; } = new();
        public bool RequireAdditionalConfirmation { get; set; } = false;
    }

    /// <summary>
    /// User-specific permission override
    /// </summary>
    public class UserPermissionOverride
    {
        public Guid UserId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public Guid DatabaseId { get; set; }
        public AiOperationPermission Permission { get; set; } = AiOperationPermission.ReadOnly;
        public List<TableRestriction> TableRestrictions { get; set; } = new();
        public string? Reason { get; set; }
        public DateTime? ExpiresAt { get; set; }
    }

    /// <summary>
    /// Permission check result
    /// </summary>
    public class PermissionCheckResult
    {
        public bool Allowed { get; set; }
        public string? Reason { get; set; }
        public AiOperationPermission? EffectivePermission { get; set; }
    }
}
