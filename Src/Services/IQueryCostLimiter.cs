namespace Wisc.Mind.Services
{
    /// <summary>
    /// نتيجة تحقق من تكلفة الاستعلام
    /// </summary>
    public class QueryCostValidationResult
    {
        public bool IsSafe { get; set; }
        public string? RejectionReason { get; set; }
        public string? ModifiedSql { get; set; }
        public List<string> AppliedLimits { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
        public int EstimatedRowCount { get; set; }
        public int TimeoutSeconds { get; set; } = 30;
    }

    /// <summary>
    /// خدمة تحديد تكلفة الاستعلام - منع الاستعلامات الكارثية
    /// </summary>
    public interface IQueryCostLimiter
    {
        /// <summary>
        /// التحقق من تكلفة الاستعلام قبل التنفيذ
        /// </summary>
        Task<QueryCostValidationResult> ValidateQueryCostAsync(string sql, string dbType);

        /// <summary>
        /// إضافة حدود الأمان للاستعلام (TOP/ROWCOUNT)
        /// </summary>
        string AddSafetyLimits(string sql, string dbType, int maxRows = 1000);

        /// <summary>
        /// التحقق من وجود Cross Joins خطرة
        /// </summary>
        bool HasDangerousCrossJoin(string sql);

        /// <summary>
        /// حساب تقديري لعدد الصفوف المتوقعة
        /// </summary>
        int EstimateRowCount(string sql);
    }
}
