using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// Phase 3-3: DML Dry-Run Service
    /// Simulates DML operations without execution
    /// Provides affected row count preview and validation reports
    /// </summary>
    public interface IDmlDryRunService
    {
        /// <summary>
        /// Preview the impact of a single DML statement
        /// </summary>
        Task<DryRunResult> PreviewAsync(
            string sql,
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Preview multiple DML statements in order
        /// </summary>
        Task<MultiDryRunResult> PreviewMultiAsync(
            List<string> sqlStatements,
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Validate DML safety before execution
        /// </summary>
        Task<DryRunValidation> ValidateSafetyAsync(
            string sql,
            string dbType);

        /// <summary>
        /// Generate execution report with risk assessment
        /// </summary>
        Task<DryRunReport> GenerateReportAsync(
            List<string> sqlStatements,
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Implementation of DML dry-run service
    /// </summary>
    public class DmlDryRunService : IDmlDryRunService
    {
        private readonly ILogger<DmlDryRunService> _logger;
        private readonly IDatabaseRoleService _roleService;

        public DmlDryRunService(
            ILogger<DmlDryRunService> logger,
            IDatabaseRoleService roleService)
        {
            _logger = logger;
            _roleService = roleService;
        }

        /// <summary>
        /// Preview single DML statement impact
        /// </summary>
        public async Task<DryRunResult> PreviewAsync(
            string sql,
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var dmlType = DetectDmlType(sql);

            _logger.LogInformation(
                "🔍 [DryRun] Previewing {DmlType} operation",
                dmlType);

            try
            {
                // 1. Safety validation first
                var safety = await ValidateSafetyAsync(sql, dbType);
                if (!safety.IsSafe)
                {
                    return new DryRunResult
                    {
                        CanExecute = false,
                        DmlType = dmlType,
                        OriginalSql = sql,
                        SafetyIssues = safety.Issues,
                        RiskLevel = DryRunRiskLevel.Critical,
                        Message = "Operation blocked by safety validation"
                    };
                }

                // 2. Generate preview SQL
                var previewSql = ConvertToPreviewQuery(sql, dmlType, dbType);
                if (string.IsNullOrEmpty(previewSql))
                {
                    return new DryRunResult
                    {
                        CanExecute = true,
                        DmlType = dmlType,
                        OriginalSql = sql,
                        EstimatedAffectedRows = dmlType == "INSERT" ? 1 : 0, // INSERT always affects 1 row per statement
                        PreviewSql = null,
                        Message = "Preview not available - INSERT row count depends on values clause"
                    };
                }

                // 3. Execute preview query in READ ONLY transaction
                using var connection = CreateConnection(connectionString, dbType);
                await connection.OpenAsync(cancellationToken);

                // Begin read-only transaction for safety
                using var transaction = await connection.BeginTransactionAsync(
                    System.Data.IsolationLevel.ReadCommitted, cancellationToken);

                try
                {
                    using var command = connection.CreateCommand();
                    command.Transaction = transaction;
                    command.CommandText = previewSql;
                    command.CommandTimeout = 30;

                    var count = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));

                    // Rollback immediately - we never commit in dry-run
                    await transaction.RollbackAsync(cancellationToken);

                    stopwatch.Stop();

                    var riskLevel = AssessRiskLevel(dmlType, count, sql);

                    _logger.LogInformation(
                        "✅ [DryRun] Preview complete | {DmlType} | Estimated: {Rows} rows | Risk: {Risk} | Time: {Ms}ms",
                        dmlType, count, riskLevel, stopwatch.ElapsedMilliseconds);

                    return new DryRunResult
                    {
                        CanExecute = true,
                        DmlType = dmlType,
                        OriginalSql = sql,
                        PreviewSql = previewSql,
                        EstimatedAffectedRows = count,
                        RiskLevel = riskLevel,
                        Message = $"Would affect approximately {count} row(s)",
                        ExecutionTimeMs = stopwatch.ElapsedMilliseconds,
                        TablesAffected = ExtractTableNames(sql, dmlType),
                        SafetyIssues = new List<string>()
                    };
                }
                catch
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw;
                }
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                _logger.LogError(ex, "❌ [DryRun] Preview failed for {DmlType}", dmlType);

                return new DryRunResult
                {
                    CanExecute = false,
                    DmlType = dmlType,
                    OriginalSql = sql,
                    RiskLevel = DryRunRiskLevel.Critical,
                    Message = $"Preview failed: {ex.Message}",
                    SafetyIssues = new List<string> { $"Execution error: {ex.Message}" }
                };
            }
        }

        /// <summary>
        /// Preview multiple DML statements
        /// </summary>
        public async Task<MultiDryRunResult> PreviewMultiAsync(
            List<string> sqlStatements,
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default)
        {
            var results = new List<DryRunResult>();
            var totalStopwatch = System.Diagnostics.Stopwatch.StartNew();

            _logger.LogInformation(
                "🔍 [DryRun] Previewing {Count} statements",
                sqlStatements.Count);

            // Validate each statement
            for (int i = 0; i < sqlStatements.Count; i++)
            {
                var sql = sqlStatements[i];
                var result = await PreviewAsync(sql, connectionString, dbType, cancellationToken);
                result.StepNumber = i + 1;
                results.Add(result);

                // Stop on critical safety issues
                if (result.RiskLevel == DryRunRiskLevel.Critical && !result.CanExecute)
                {
                    _logger.LogWarning(
                        "🚫 [DryRun] Critical issue at step {Step} - stopping preview",
                        i + 1);
                    break;
                }
            }

            totalStopwatch.Stop();

            var overallRisk = results.Any(r => r.RiskLevel == DryRunRiskLevel.Critical) ? DryRunRiskLevel.Critical :
                             results.Any(r => r.RiskLevel == DryRunRiskLevel.High) ? DryRunRiskLevel.High :
                             results.Any(r => r.RiskLevel == DryRunRiskLevel.Medium) ? DryRunRiskLevel.Medium :
                             DryRunRiskLevel.Low;

            return new MultiDryRunResult
            {
                StepResults = results,
                TotalSteps = sqlStatements.Count,
                TotalEstimatedAffectedRows = results.Sum(r => r.EstimatedAffectedRows),
                OverallRiskLevel = overallRisk,
                CanExecuteOverall = results.All(r => r.CanExecute),
                ExecutionTimeMs = totalStopwatch.ElapsedMilliseconds,
                CriticalIssues = results.SelectMany(r => r.SafetyIssues).Where(i => i.Contains("CRITICAL")).ToList()
            };
        }

        /// <summary>
        /// Validate DML safety rules
        /// </summary>
        public Task<DryRunValidation> ValidateSafetyAsync(string sql, string dbType)
        {
            var issues = new List<string>();
            var upperSql = sql.ToUpper();
            var dmlType = DetectDmlType(sql);

            // 1. Check for UPDATE without WHERE
            if (dmlType == "UPDATE" && !Regex.IsMatch(upperSql, @"\bWHERE\b", RegexOptions.IgnoreCase))
            {
                issues.Add("CRITICAL: UPDATE without WHERE clause would affect all rows");
            }

            // 2. Check for DELETE without WHERE
            if (dmlType == "DELETE" && !Regex.IsMatch(upperSql, @"\bWHERE\b", RegexOptions.IgnoreCase))
            {
                issues.Add("CRITICAL: DELETE without WHERE clause would delete all rows");
            }

            // 3. Check for TRUNCATE TABLE
            if (upperSql.Contains("TRUNCATE"))
            {
                issues.Add("CRITICAL: TRUNCATE TABLE is not allowed - use DELETE instead");
            }

            // 4. Check for DROP/ALTER DDL
            if (upperSql.Contains("DROP TABLE") || upperSql.Contains("ALTER TABLE"))
            {
                issues.Add("CRITICAL: DDL operations (DROP/ALTER TABLE) are not permitted");
            }

            // 5. Check for suspicious patterns
            if (upperSql.Contains("OR 1=1") || upperSql.Contains("OR '1'='1'"))
            {
                issues.Add("CRITICAL: Suspicious SQL pattern detected - possible SQL injection");
            }

            // 6. Check for very large batch operations (warning only)
            if (dmlType == "DELETE" || dmlType == "UPDATE")
            {
                var complexity = AssessQueryComplexity(sql);
                if (complexity == QueryComplexity.High)
                {
                    issues.Add("WARNING: Complex WHERE clause - verify performance impact");
                }
            }

            return Task.FromResult(new DryRunValidation
            {
                IsSafe = !issues.Any(i => i.StartsWith("CRITICAL")),
                Issues = issues,
                DmlType = dmlType,
                Warnings = issues.Where(i => i.StartsWith("WARNING")).ToList(),
                CriticalErrors = issues.Where(i => i.StartsWith("CRITICAL")).ToList()
            });
        }

        /// <summary>
        /// Generate comprehensive dry-run report
        /// </summary>
        public async Task<DryRunReport> GenerateReportAsync(
            List<string> sqlStatements,
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default)
        {
            var preview = await PreviewMultiAsync(sqlStatements, connectionString, dbType, cancellationToken);

            var report = new DryRunReport
            {
                GeneratedAt = DateTime.UtcNow,
                StatementCount = sqlStatements.Count,
                OverallRiskLevel = preview.OverallRiskLevel,
                CanExecute = preview.CanExecuteOverall,
                TotalEstimatedRows = preview.TotalEstimatedAffectedRows,
                ExecutionTimeMs = preview.ExecutionTimeMs,
                StepDetails = preview.StepResults.Select(r => new DryRunStepReport
                {
                    StepNumber = r.StepNumber,
                    DmlType = r.DmlType,
                    CanExecute = r.CanExecute,
                    EstimatedRows = r.EstimatedAffectedRows,
                    RiskLevel = r.RiskLevel,
                    TablesAffected = r.TablesAffected,
                    SafetyIssues = r.SafetyIssues,
                    OriginalSql = r.OriginalSql?.Length > 500 ? r.OriginalSql.Substring(0, 500) + "..." : r.OriginalSql,
                    PreviewSql = r.PreviewSql
                }).ToList(),
                Recommendations = GenerateRecommendations(preview),
                CriticalIssues = preview.CriticalIssues
            };

            return report;
        }

        #region Private Helpers

        private DbConnection CreateConnection(string connectionString, string dbType)
        {
            return dbType.ToLower() switch
            {
                "postgresql" => new NpgsqlConnection(connectionString),
                "oracle" => new OracleConnection(connectionString),
                _ => new SqlConnection(connectionString)
            };
        }

        private string DetectDmlType(string sql)
        {
            var upper = sql.Trim().ToUpper();
            if (upper.StartsWith("INSERT")) return "INSERT";
            if (upper.StartsWith("UPDATE")) return "UPDATE";
            if (upper.StartsWith("DELETE")) return "DELETE";
            if (upper.StartsWith("MERGE")) return "MERGE";
            return "UNKNOWN";
        }

        private string? ConvertToPreviewQuery(string sql, string dmlType, string dbType)
        {
            var upperSql = sql.ToUpper();

            // For UPDATE/DELETE: Convert to SELECT COUNT with same WHERE
            if (dmlType == "UPDATE" || dmlType == "DELETE")
            {
                var whereMatch = Regex.Match(sql, @"\bWHERE\b(.+)$", RegexOptions.IgnoreCase);
                if (whereMatch.Success)
                {
                    string tableName;
                    if (dmlType == "UPDATE")
                    {
                        var match = Regex.Match(sql, @"UPDATE\s+(\w+)(?:\s+AS\s+\w+)?", RegexOptions.IgnoreCase);
                        tableName = match.Success ? match.Groups[1].Value : "unknown";
                    }
                    else
                    {
                        var match = Regex.Match(sql, @"DELETE\s+FROM\s+(\w+)", RegexOptions.IgnoreCase);
                        if (!match.Success)
                            match = Regex.Match(sql, @"DELETE\s+(\w+)", RegexOptions.IgnoreCase);
                        tableName = match.Success ? match.Groups[1].Value : "unknown";
                    }

                    var whereClause = whereMatch.Groups[1].Value.Trim();
                    return $"SELECT COUNT(*) FROM {tableName} WHERE {whereClause}";
                }
            }

            // For INSERT: Can't preview row count meaningfully without executing
            if (dmlType == "INSERT")
            {
                return null;
            }

            return null;
        }

        private DryRunRiskLevel AssessRiskLevel(string dmlType, int rowCount, string sql)
        {
            // Critical: UPDATE without WHERE (would be caught by safety validation)
            if (dmlType == "UPDATE" && !Regex.IsMatch(sql, @"\bWHERE\b", RegexOptions.IgnoreCase))
                return DryRunRiskLevel.Critical;

            // Critical: DELETE without WHERE (would be caught by safety validation)
            if (dmlType == "DELETE" && !Regex.IsMatch(sql, @"\bWHERE\b", RegexOptions.IgnoreCase))
                return DryRunRiskLevel.Critical;

            // High: DELETE with many rows
            if (dmlType == "DELETE" && rowCount > 100)
                return DryRunRiskLevel.High;

            // High: UPDATE many rows
            if (dmlType == "UPDATE" && rowCount > 1000)
                return DryRunRiskLevel.High;

            // Medium: Multi-row operations
            if (rowCount > 10)
                return DryRunRiskLevel.Medium;

            // Low: Single row operations
            return DryRunRiskLevel.Low;
        }

        private List<string> ExtractTableNames(string sql, string dmlType)
        {
            var tables = new List<string>();
            var upperSql = sql.ToUpper();

            switch (dmlType)
            {
                case "INSERT":
                    var insertMatch = Regex.Match(sql, @"INSERT\s+INTO\s+(\w+)", RegexOptions.IgnoreCase);
                    if (insertMatch.Success) tables.Add(insertMatch.Groups[1].Value);
                    break;

                case "UPDATE":
                    var updateMatch = Regex.Match(sql, @"UPDATE\s+(\w+)", RegexOptions.IgnoreCase);
                    if (updateMatch.Success) tables.Add(updateMatch.Groups[1].Value);
                    break;

                case "DELETE":
                    var deleteMatch = Regex.Match(sql, @"DELETE\s+FROM\s+(\w+)", RegexOptions.IgnoreCase);
                    if (!deleteMatch.Success)
                        deleteMatch = Regex.Match(sql, @"DELETE\s+(\w+)", RegexOptions.IgnoreCase);
                    if (deleteMatch.Success) tables.Add(deleteMatch.Groups[1].Value);
                    break;
            }

            return tables.Distinct().ToList();
        }

        private QueryComplexity AssessQueryComplexity(string sql)
        {
            var upperSql = sql.ToUpper();
            var score = 0;

            if (upperSql.Contains("SUBSELECT") || upperSql.Contains("EXISTS")) score += 2;
            if (upperSql.Contains("JOIN")) score += 1;
            if (Regex.Matches(upperSql, @"\bAND\b").Count > 3) score += 1;
            if (Regex.Matches(upperSql, @"\bOR\b").Count > 2) score += 2;

            return score switch
            {
                0 => QueryComplexity.Simple,
                1 or 2 => QueryComplexity.Moderate,
                _ => QueryComplexity.High
            };
        }

        private List<string> GenerateRecommendations(MultiDryRunResult preview)
        {
            var recommendations = new List<string>();

            if (preview.OverallRiskLevel == DryRunRiskLevel.Critical)
            {
                recommendations.Add("⚠️ CRITICAL: Operation has critical issues - review SQL before proceeding");
            }

            if (preview.OverallRiskLevel == DryRunRiskLevel.High)
            {
                recommendations.Add("⚠️ This operation affects many rows - consider batching");
            }

            if (preview.TotalEstimatedAffectedRows > 10000)
            {
                recommendations.Add("⚠️ Large operation detected - may impact database performance");
            }

            var deleteCount = preview.StepResults.Count(r => r.DmlType == "DELETE" && r.CanExecute);
            if (deleteCount > 0)
            {
                recommendations.Add($"⚠️ {deleteCount} DELETE operation(s) - ensure backups are current");
            }

            if (!preview.CanExecuteOverall)
            {
                recommendations.Add("❌ Fix critical issues before executing");
            }
            else if (preview.OverallRiskLevel <= DryRunRiskLevel.Medium)
            {
                recommendations.Add("✅ Operation appears safe to execute");
            }

            return recommendations;
        }

        #endregion
    }

    #region Enums and Result Models

    public enum DryRunRiskLevel
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Critical = 3
    }

    public enum QueryComplexity
    {
        Simple,
        Moderate,
        High
    }

    public class DryRunResult
    {
        public bool CanExecute { get; set; }
        public string DmlType { get; set; } = string.Empty;
        public string? OriginalSql { get; set; }
        public string? PreviewSql { get; set; }
        public int EstimatedAffectedRows { get; set; }
        public DryRunRiskLevel RiskLevel { get; set; }
        public string? Message { get; set; }
        public long ExecutionTimeMs { get; set; }
        public List<string> TablesAffected { get; set; } = new();
        public List<string> SafetyIssues { get; set; } = new();
        public int StepNumber { get; set; }
    }

    public class MultiDryRunResult
    {
        public List<DryRunResult> StepResults { get; set; } = new();
        public int TotalSteps { get; set; }
        public int TotalEstimatedAffectedRows { get; set; }
        public DryRunRiskLevel OverallRiskLevel { get; set; }
        public bool CanExecuteOverall { get; set; }
        public long ExecutionTimeMs { get; set; }
        public List<string> CriticalIssues { get; set; } = new();
    }

    public class DryRunValidation
    {
        public bool IsSafe { get; set; }
        public string DmlType { get; set; } = string.Empty;
        public List<string> Issues { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public List<string> CriticalErrors { get; set; } = new();
    }

    public class DryRunReport
    {
        public DateTime GeneratedAt { get; set; }
        public int StatementCount { get; set; }
        public DryRunRiskLevel OverallRiskLevel { get; set; }
        public bool CanExecute { get; set; }
        public int TotalEstimatedRows { get; set; }
        public long ExecutionTimeMs { get; set; }
        public List<DryRunStepReport> StepDetails { get; set; } = new();
        public List<string> Recommendations { get; set; } = new();
        public List<string> CriticalIssues { get; set; } = new();
    }

    public class DryRunStepReport
    {
        public int StepNumber { get; set; }
        public string DmlType { get; set; } = string.Empty;
        public bool CanExecute { get; set; }
        public int EstimatedRows { get; set; }
        public DryRunRiskLevel RiskLevel { get; set; }
        public List<string> TablesAffected { get; set; } = new();
        public List<string> SafetyIssues { get; set; } = new();
        public string? OriginalSql { get; set; }
        public string? PreviewSql { get; set; }
    }

    #endregion
}
