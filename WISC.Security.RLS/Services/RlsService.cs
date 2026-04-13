using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace WISC.Security.RLS
{
    /// <summary>
    /// RLS Service - High-level orchestration
    /// </summary>
    public class RlsService : IRlsService
    {
        private readonly IUserContext _userContext;
        private readonly ILogger<RlsService>? _logger;
        private readonly SqlParser _parser;
        private readonly TenantInjector _injector;

        // In-memory policy store for standalone operation
        private readonly Dictionary<Guid, List<RlsPolicy>> _policyStore;

        public RlsService(IUserContext userContext, ILogger<RlsService>? logger = null)
        {
            _userContext = userContext;
            _logger = logger;
            _parser = new SqlParser();
            _injector = new TenantInjector();
            _policyStore = new Dictionary<Guid, List<RlsPolicy>>();
        }

        /// <summary>
        /// Add policies to the in-memory store (for testing)
        /// </summary>
        public void AddPolicies(Guid databaseId, IEnumerable<RlsPolicy> policies)
        {
            if (!_policyStore.ContainsKey(databaseId))
                _policyStore[databaseId] = new List<RlsPolicy>();
            
            _policyStore[databaseId].AddRange(policies);
        }

        public Task<RlsRewriteResult> ApplyRlsAsync(string sql, Guid databaseId)
        {
            var result = new RlsRewriteResult
            {
                OriginalSql = sql
            };

            // Check bypass
            if (CanBypassRls())
            {
                result.ModifiedSql = sql;
                result.RlsApplied = false;
                result.Warnings.Add("RLS bypassed - user has bypass role");
                return Task.FromResult(result);
            }

            // Get tenant
            var tenantId = _userContext.TenantId;
            if (!tenantId.HasValue)
            {
                result.Warnings.Add("No tenant context - RLS not applied");
                result.ModifiedSql = sql;
                return Task.FromResult(result);
            }

            result.TenantId = tenantId;

            // Get policies
            var policies = GetPoliciesForDatabase(databaseId);
            if (!policies.Any())
            {
                result.Warnings.Add("No RLS policies configured for database");
                result.ModifiedSql = sql;
                return Task.FromResult(result);
            }

            // Parse SQL
            var parsed = _parser.Parse(sql);
            var tables = parsed.Tables.Select(t => t.Name).ToList();

            // Find matching policies
            var matchingPolicies = policies.Where(p => tables.Contains(p.TableName, StringComparer.OrdinalIgnoreCase)).ToList();
            
            if (!matchingPolicies.Any())
            {
                result.Warnings.Add("No matching RLS policies for tables in query");
                result.ModifiedSql = sql;
                return Task.FromResult(result);
            }

            // Apply injection
            var tablesToProtect = matchingPolicies.Select(p => p.TableName).ToList();
            result.ModifiedSql = _injector.InjectIntoTables(sql, tablesToProtect, "TenantId", tenantId.Value);
            result.RlsApplied = true;
            result.ProtectedTables = tablesToProtect;

            _logger?.LogDebug("RLS applied to tables: {Tables}", string.Join(", ", tablesToProtect));

            return Task.FromResult(result);
        }

        public RlsRewriteResult ApplyRlsDirect(string sql, Guid tenantId, RlsPolicy policy)
        {
            var result = new RlsRewriteResult
            {
                OriginalSql = sql,
                TenantId = tenantId
            };

            var parser = new SqlParser();
            var parsed = parser.Parse(sql);
            var hasTable = parsed.Tables.Any(t => 
                t.Name.Equals(policy.TableName, StringComparison.OrdinalIgnoreCase));

            if (!hasTable)
            {
                result.ModifiedSql = sql;
                result.Warnings.Add($"Table {policy.TableName} not found in SQL");
                return result;
            }

            result.ModifiedSql = _injector.InjectIntoTable(sql, policy.TableName, policy.TenantColumn, tenantId);
            result.RlsApplied = true;
            result.ProtectedTables.Add(policy.TableName);

            return result;
        }

        public bool CanBypassRls(string? tableName = null)
        {
            var bypassRoles = new[] { "SystemAdmin", "RLS_Bypass", "DBA" };
            return _userContext.Roles.Any(r => bypassRoles.Contains(r, StringComparer.OrdinalIgnoreCase));
        }

        public Task<IReadOnlyList<RlsPolicy>> GetPoliciesAsync(Guid databaseId)
        {
            var policies = GetPoliciesForDatabase(databaseId);
            return Task.FromResult<IReadOnlyList<RlsPolicy>>(policies.ToList());
        }

        public RlsValidationResult ValidateCoverage(string sql, IReadOnlyList<RlsPolicy> policies)
        {
            var result = new RlsValidationResult();
            var parsed = _parser.Parse(sql);
            var tables = parsed.Tables.Select(t => t.Name).ToList();

            var protectedTables = policies.Select(p => p.TableName).ToList();
            var unprotected = tables.Where(t => !protectedTables.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();

            result.IsValid = unprotected.Count == 0;
            result.UnprotectedTables = unprotected;

            if (unprotected.Any())
            {
                result.Warnings.Add($"Tables without RLS: {string.Join(", ", unprotected)}");
            }

            return result;
        }

        private List<RlsPolicy> GetPoliciesForDatabase(Guid databaseId)
        {
            return _policyStore.TryGetValue(databaseId, out var policies) 
                ? policies 
                : new List<RlsPolicy>();
        }
    }
}
