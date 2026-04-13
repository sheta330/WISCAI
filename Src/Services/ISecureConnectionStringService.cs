namespace Wisc.Mind.Services
{
    /// <summary>
    /// نتيجة فك تشفير Connection String
    /// </summary>
    public class DecryptionResult
    {
        public bool Success { get; set; }
        public string? ConnectionString { get; set; }
        public string? Error { get; set; }
    }

    /// <summary>
    /// خدمة تشفير Connection Strings - حماية في الذاكرة
    /// Task 8: Secure Connection Strings
    /// </summary>
    public interface ISecureConnectionStringService
    {
        /// <summary>
        /// تشفير Connection String
        /// </summary>
        string Encrypt(string connectionString);

        /// <summary>
        /// فك تشفير Connection String
        /// </summary>
        DecryptionResult Decrypt(string encryptedConnectionString);

        /// <summary>
        /// إنشاء SecureConnectionString object (يقوم بمسح الذاكرة تلقائياً)
        /// </summary>
        SecureConnectionString CreateSecure(string connectionString);

        /// <summary>
        /// تخزين Connection String مشفر مؤقتاً (Cache)
        /// </summary>
        void StoreInMemory(Guid databaseId, string encryptedConnectionString, TimeSpan? expiration = null);

        /// <summary>
        /// استرجاع Connection String من الذاكرة
        /// </summary>
        DecryptionResult RetrieveFromMemory(Guid databaseId);

        /// <summary>
        /// مسح Connection String من الذاكرة
        /// </summary>
        void ClearFromMemory(Guid databaseId);
    }
}
