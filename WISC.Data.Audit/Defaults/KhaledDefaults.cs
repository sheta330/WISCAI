namespace WISC.Data.Audit
{
    /// <summary>
    /// Khaled's Hardcoded Defaults - Zero Configuration
    /// These values are used as fallback if no configuration is provided
    /// </summary>
    public static class KhaledDefaults
    {
        /// <summary>
        /// Default Outbox Table Name
        /// </summary>
        public const string OutboxTable = "TransactionOutbox";

        /// <summary>
        /// Default Audit Log Table Name
        /// </summary>
        public const string AuditTable = "AuditLogs";

        /// <summary>
        /// Default Timestamp Column Name
        /// </summary>
        public const string TimestampColumn = "CreatedAt";

        /// <summary>
        /// Default Status Column for Outbox
        /// </summary>
        public const string StatusColumn = "Status";

        /// <summary>
        /// Default Retry Count Column
        /// </summary>
        public const string RetryCountColumn = "RetryCount";

        /// <summary>
        /// Default ID Column Name
        /// </summary>
        public const string IdColumn = "Id";

        /// <summary>
        /// Default Transaction ID Column
        /// </summary>
        public const string TransactionIdColumn = "TransactionId";

        /// <summary>
        /// Maximum retries before dead letter
        /// </summary>
        public const int MaxRetries = 5;

        /// <summary>
        /// Alert threshold for unprocessed items
        /// </summary>
        public const int AlertThreshold = 100;

        /// <summary>
        /// Default batch size for processing
        /// </summary>
        public const int DefaultBatchSize = 50;

        /// <summary>
        /// Get current UTC timestamp (Khaled's Standard)
        /// </summary>
        public static DateTime GetTimestamp() => DateTime.UtcNow;
    }
}
