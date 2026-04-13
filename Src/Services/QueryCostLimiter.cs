using System.Text.RegularExpressions;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// تنفيذ خدمة تحديد تكلفة الاستعلام
    /// تمنع Cross Joins والاستعلامات الكارثية التي قد تسبب Crash
    /// </summary>
    public class QueryCostLimiter : IQueryCostLimiter
    {
        private readonly ILogger<QueryCostLimiter> _logger;

        // حدود الأمان الافتراضية
        private const int DEFAULT_MAX_ROWS = 1000;
        private const int DEFAULT_TIMEOUT_SECONDS = 30;
        private const int MAX_JOIN_COUNT = 5; // أقصى عدد جداول في JOIN

        // أنماط خطيرة للكشف عنها
        private static readonly string[] DangerousPatterns = new[]
        {
            @"SELECT\s+\*\s+FROM\s+(\w+)\s*,\s*(\w+)",  // Cross Join ضمني: SELECT * FROM Table1, Table2
            @"CROSS\s+JOIN",                               // Cross Join صريح
            @"SELECT\s+DISTINCT\s+\*\s+FROM",             // DISTINCT * على جداول كبيرة
            @"SELECT\s+\*\s+FROM\s+\w+\s*$",            // SELECT * بدون WHERE أو LIMIT
            @"GROUP\s+BY.*HAVING",                        // HAVING غالباً بطيء
            @"ORDER\s+BY.*NULLS\s+(FIRST|LAST)",          // ترتيب مع NULLS
            @"UNION\s+ALL",                               // UNION ALL بدون LIMIT
            @"FULL\s+OUTER\s+JOIN",                       // FULL OUTER JOIN بطيء
        };

        // أنماط COUNT/AGGREGATE الثقيلة
        private static readonly string[] HeavyAggregatePatterns = new[]
        {
            @"COUNT\s*\(\s*DISTINCT",
            @"SUM\s*\(\s*CASE",
            @"COUNT\s*\(\s*\*\s*\)\s+OVER\s*\(",
        };

        public QueryCostLimiter(ILogger<QueryCostLimiter> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// التحقق الشامل من تكلفة الاستعلام
        /// </summary>
        public Task<QueryCostValidationResult> ValidateQueryCostAsync(string sql, string dbType)
        {
            var result = new QueryCostValidationResult { IsSafe = true };
            var normalizedSql = NormalizeSql(sql);

            _logger.LogInformation("🔍 Validating query cost for {DbType} query", dbType);

            // 1. فحص Cross Joins الخطرة
            if (HasDangerousCrossJoin(normalizedSql))
            {
                result.IsSafe = false;
                result.RejectionReason = "Dangerous CROSS JOIN detected - can cause cartesian product explosion";
                _logger.LogWarning("🚫 Query rejected: Dangerous CROSS JOIN | SQL: {SqlPreview}",
                    sql.Substring(0, Math.Min(100, sql.Length)));
                return Task.FromResult(result);
            }

            // 2. فحص عدد الجداول في JOIN
            var joinCount = CountJoins(normalizedSql);
            if (joinCount > MAX_JOIN_COUNT)
            {
                result.IsSafe = false;
                result.RejectionReason = $"Too many JOINs ({joinCount}) - maximum allowed is {MAX_JOIN_COUNT}";
                _logger.LogWarning("🚫 Query rejected: Excessive JOINs ({JoinCount})", joinCount);
                return Task.FromResult(result);
            }

            // 3. فحص الأنماط الخطرة
            foreach (var pattern in DangerousPatterns)
            {
                if (Regex.IsMatch(normalizedSql, pattern, RegexOptions.IgnoreCase))
                {
                    result.IsSafe = false;
                    result.RejectionReason = $"Dangerous pattern detected: {pattern}";
                    _logger.LogWarning("🚫 Query rejected: Pattern '{Pattern}' detected", pattern);
                    return Task.FromResult(result);
                }
            }

            // 4. فحص الـ Aggregates الثقيلة
            foreach (var pattern in HeavyAggregatePatterns)
            {
                if (Regex.IsMatch(normalizedSql, pattern, RegexOptions.IgnoreCase))
                {
                    result.Warnings.Add($"Heavy aggregate detected: {pattern}");
                    _logger.LogInformation("⚠️ Heavy aggregate detected: {Pattern}", pattern);
                }
            }

            // 5. تقدير عدد الصفوف
            result.EstimatedRowCount = EstimateRowCount(normalizedSql);

            // 6. إضافة حدود الأمان
            result.ModifiedSql = AddSafetyLimits(sql, dbType, DEFAULT_MAX_ROWS);
            result.AppliedLimits.Add($"TOP/ROWCOUNT {DEFAULT_MAX_ROWS}");
            result.AppliedLimits.Add($"Timeout {DEFAULT_TIMEOUT_SECONDS}s");
            result.TimeoutSeconds = DEFAULT_TIMEOUT_SECONDS;

            _logger.LogInformation(
                "✅ Query cost validation passed | Joins: {JoinCount} | Est. Rows: {RowCount} | Limits applied: {Limits}",
                joinCount, result.EstimatedRowCount, string.Join(", ", result.AppliedLimits));

            return Task.FromResult(result);
        }

        /// <summary>
        /// إضافة حدود الأمان للاستعلام
        /// </summary>
        public string AddSafetyLimits(string sql, string dbType, int maxRows = 1000)
        {
            var upper = sql.ToUpper().Trim();
            var modifiedSql = sql.Trim();

            // التحقق إذا كان الاستعلام يحتوي على TOP/LIMIT/FETCH بالفعل
            if (upper.Contains("TOP") || upper.Contains("LIMIT") || upper.Contains("FETCH"))
            {
                _logger.LogDebug("Query already has row limit, skipping safety limit");
                return modifiedSql;
            }

            // إضافة حد حسب نوع القاعدة
            var normalizedDbType = dbType.ToLower().Trim();

            if (normalizedDbType.Contains("sql") || normalizedDbType.Contains("mssql"))
            {
                // SQL Server: إضافة TOP بعد SELECT
                if (upper.StartsWith("SELECT ") && !upper.Contains(" TOP "))
                {
                    modifiedSql = Regex.Replace(
                        modifiedSql,
                        @"^\s*SELECT\s+",
                        $"SELECT TOP {maxRows} ",
                        RegexOptions.IgnoreCase);
                }
            }
            else if (normalizedDbType.Contains("oracle"))
            {
                // Oracle: استخدام FETCH FIRST
                if (!upper.Contains("FETCH"))
                {
                    modifiedSql = $"{modifiedSql}\nFETCH FIRST {maxRows} ROWS ONLY";
                }
            }
            else if (normalizedDbType.Contains("postgres") || normalizedDbType.Contains("mysql"))
            {
                // PostgreSQL/MySQL: إضافة LIMIT
                if (!upper.Contains("LIMIT"))
                {
                    modifiedSql = $"{modifiedSql} LIMIT {maxRows}";
                }
            }
            else
            {
                // افتراضي: محاولة إضافة LIMIT
                if (!upper.Contains("LIMIT") && !upper.Contains("TOP"))
                {
                    modifiedSql = $"{modifiedSql} LIMIT {maxRows}";
                }
            }

            _logger.LogDebug("Added safety limit: {Limit} rows | DB Type: {DbType}", maxRows, dbType);
            return modifiedSql;
        }

        /// <summary>
        /// الكشف عن Cross Joins الخطرة
        /// </summary>
        public bool HasDangerousCrossJoin(string sql)
        {
            var normalized = NormalizeSql(sql);

            // 1. Cross Join صريح
            if (Regex.IsMatch(normalized, @"\bCROSS\s+JOIN\b", RegexOptions.IgnoreCase))
            {
                // التحقق إذا كان هناك WHERE clause (قد يكون مقصوداً)
                var afterJoin = Regex.Split(normalized, @"CROSS\s+JOIN", RegexOptions.IgnoreCase).LastOrDefault() ?? "";
                if (!Regex.IsMatch(afterJoin, @"\bWHERE\b", RegexOptions.IgnoreCase))
                {
                    _logger.LogDebug("Explicit CROSS JOIN without WHERE detected");
                    return true;
                }
            }

            // 2. Cross Join ضمني (فاصلة بين الجداول بدون JOIN)
            var fromMatch = Regex.Match(normalized, @"\bFROM\s+(.+?)(?:\bWHERE\b|\bGROUP\b|\bORDER\b|$)", RegexOptions.IgnoreCase);
            if (fromMatch.Success)
            {
                var fromClause = fromMatch.Groups[1].Value;
                // إذا وجدنا فواصل بدون JOIN keywords
                if (fromClause.Contains(',') &&
                    !Regex.IsMatch(fromClause, @"\bJOIN\b", RegexOptions.IgnoreCase) &&
                    !Regex.IsMatch(normalized, @"\bWHERE\b", RegexOptions.IgnoreCase))
                {
                    _logger.LogDebug("Implicit CROSS JOIN (comma in FROM without WHERE) detected");
                    return true;
                }
            }

            // 3. JOIN بدون شرط (ON clause)
            var joinMatches = Regex.Matches(normalized, @"\bJOIN\s+(\w+)", RegexOptions.IgnoreCase);
            foreach (Match match in joinMatches)
            {
                var afterTable = normalized.Substring(match.Index + match.Length);
                if (!Regex.IsMatch(afterTable, @"^\s*\bON\b", RegexOptions.IgnoreCase) &&
                    !Regex.IsMatch(afterTable, @"^\s*\bUSING\b", RegexOptions.IgnoreCase))
                {
                    _logger.LogDebug("JOIN without ON/USING clause detected");
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// تقدير عدد الصفوف المتوقعة (تقدير بسيط)
        /// </summary>
        public int EstimateRowCount(string sql)
        {
            var normalized = NormalizeSql(sql);
            var baseEstimate = 1000; // تقدير افتراضي

            // عامل التضخيم حسب العمليات
            var inflationFactors = new List<double> { 1.0 };

            // GROUP BY يزيد التكلفة
            if (Regex.IsMatch(normalized, @"\bGROUP\s+BY\b", RegexOptions.IgnoreCase))
            {
                inflationFactors.Add(0.5); // تقليل لأن GROUP BY يجمع
            }

            // DISTINCT مكلف
            if (Regex.IsMatch(normalized, @"\bDISTINCT\b", RegexOptions.IgnoreCase))
            {
                inflationFactors.Add(2.0);
            }

            // JOINs تضيف تكلفة
            var joinCount = CountJoins(normalized);
            if (joinCount > 0)
            {
                inflationFactors.Add(Math.Pow(2, joinCount)); // تضاعف مع كل JOIN
            }

            // WHERE clause يقلل النتائج
            if (Regex.IsMatch(normalized, @"\bWHERE\b", RegexOptions.IgnoreCase))
            {
                inflationFactors.Add(0.1);
            }

            // LIMIT/TOP يحدد النتائج
            var limitMatch = Regex.Match(normalized, @"\b(?:TOP|LIMIT)\s+(\d+)", RegexOptions.IgnoreCase);
            if (limitMatch.Success && int.TryParse(limitMatch.Groups[1].Value, out var limit))
            {
                return Math.Min(limit, DEFAULT_MAX_ROWS);
            }

            var finalEstimate = (int)(baseEstimate * inflationFactors.Aggregate(1.0, (a, b) => a * b));
            return Math.Min(finalEstimate, 1000000); // حد أقصى 1M صف
        }

        // ==================== Helpers ====================

        private string NormalizeSql(string sql)
        {
            // إزالة التعليقات والمسافات الزائدة
            var cleaned = Regex.Replace(sql, @"--.*$", "", RegexOptions.Multiline);
            cleaned = Regex.Replace(cleaned, @"/\*.*?\*/", "", RegexOptions.Singleline);
            cleaned = Regex.Replace(cleaned, @"\s+", " ");
            return cleaned.Trim();
        }

        private int CountJoins(string sql)
        {
            var normalized = NormalizeSql(sql);
            var joinMatches = Regex.Matches(normalized, @"\bJOIN\b", RegexOptions.IgnoreCase);
            return joinMatches.Count;
        }
    }
}
