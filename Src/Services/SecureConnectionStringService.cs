using System.Security.Cryptography;
using System.Text;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// تنفيذ خدمة تشفير Connection Strings
    /// يستخدم DPAPI للتشفير (Windows Data Protection API)
    /// Task 8: Secure Connection Strings
    /// </summary>
    public class SecureConnectionStringService : ISecureConnectionStringService, IDisposable
    {
        private readonly ILogger<SecureConnectionStringService> _logger;
        private readonly Dictionary<Guid, SecureCacheEntry> _memoryCache = new();
        private readonly object _lock = new();
        private readonly Timer _cleanupTimer;

        // DPAPI scope - CurrentUser means only the current user can decrypt
        private readonly DataProtectionScope _protectionScope = DataProtectionScope.CurrentUser;

        public SecureConnectionStringService(ILogger<SecureConnectionStringService> logger)
        {
            _logger = logger;
            // Cleanup timer every 5 minutes
            _cleanupTimer = new Timer(CleanupExpiredEntries, null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
        }

        /// <summary>
        /// تشفير Connection String باستخدام DPAPI
        /// </summary>
        public string Encrypt(string connectionString)
        {
            if (string.IsNullOrEmpty(connectionString))
                throw new ArgumentException("Connection string cannot be null or empty", nameof(connectionString));

            try
            {
                var bytes = Encoding.UTF8.GetBytes(connectionString);
                var encrypted = ProtectedData.Protect(bytes, null, _protectionScope);
                var base64 = Convert.ToBase64String(encrypted);

                _logger.LogDebug("🔐 Connection string encrypted successfully");
                return base64;
            }
            catch (CryptographicException ex)
            {
                _logger.LogError(ex, "❌ Failed to encrypt connection string");
                throw;
            }
        }

        /// <summary>
        /// فك تشفير Connection String
        /// </summary>
        public DecryptionResult Decrypt(string encryptedConnectionString)
        {
            if (string.IsNullOrEmpty(encryptedConnectionString))
            {
                return new DecryptionResult
                {
                    Success = false,
                    Error = "Encrypted connection string is null or empty"
                };
            }

            try
            {
                var encrypted = Convert.FromBase64String(encryptedConnectionString);
                var decrypted = ProtectedData.Unprotect(encrypted, null, _protectionScope);
                var connectionString = Encoding.UTF8.GetString(decrypted);

                _logger.LogDebug("🔓 Connection string decrypted successfully");
                return new DecryptionResult
                {
                    Success = true,
                    ConnectionString = connectionString
                };
            }
            catch (FormatException ex)
            {
                _logger.LogError(ex, "❌ Invalid encrypted connection string format");
                return new DecryptionResult
                {
                    Success = false,
                    Error = "Invalid encrypted format"
                };
            }
            catch (CryptographicException ex)
            {
                _logger.LogError(ex, "❌ Failed to decrypt connection string - possible tampering or wrong user");
                return new DecryptionResult
                {
                    Success = false,
                    Error = "Decryption failed - access denied"
                };
            }
        }

        /// <summary>
        /// إنشاء SecureConnectionString object
        /// </summary>
        public SecureConnectionString CreateSecure(string connectionString)
        {
            var encrypted = Encrypt(connectionString);
            return new SecureConnectionString(encrypted, this);
        }

        /// <summary>
        /// تخزين Connection String مشفر في الذاكرة المؤقتة
        /// </summary>
        public void StoreInMemory(Guid databaseId, string encryptedConnectionString, TimeSpan? expiration = null)
        {
            lock (_lock)
            {
                _memoryCache[databaseId] = new SecureCacheEntry
                {
                    DatabaseId = databaseId,
                    EncryptedConnectionString = encryptedConnectionString,
                    ExpiresAt = DateTime.UtcNow.Add(expiration ?? TimeSpan.FromMinutes(30))
                };

                _logger.LogInformation(
                    "💾 Connection string stored in secure memory | Database: {DatabaseId} | Expires: {ExpiresAt}",
                    databaseId, _memoryCache[databaseId].ExpiresAt);
            }
        }

        /// <summary>
        /// استرجاع Connection String من الذاكرة
        /// </summary>
        public DecryptionResult RetrieveFromMemory(Guid databaseId)
        {
            lock (_lock)
            {
                if (!_memoryCache.TryGetValue(databaseId, out var entry))
                {
                    _logger.LogWarning("⚠️ Connection string not found in memory | Database: {DatabaseId}", databaseId);
                    return new DecryptionResult
                    {
                        Success = false,
                        Error = "Connection string not found in cache"
                    };
                }

                if (entry.IsExpired)
                {
                    _logger.LogWarning("⏰ Connection string expired | Database: {DatabaseId}", databaseId);
                    _memoryCache.Remove(databaseId);
                    return new DecryptionResult
                    {
                        Success = false,
                        Error = "Connection string expired - please re-authenticate"
                    };
                }

                _logger.LogDebug("📤 Connection string retrieved from memory | Database: {DatabaseId}", databaseId);
                return Decrypt(entry.EncryptedConnectionString);
            }
        }

        /// <summary>
        /// مسح Connection String من الذاكرة
        /// </summary>
        public void ClearFromMemory(Guid databaseId)
        {
            lock (_lock)
            {
                if (_memoryCache.Remove(databaseId))
                {
                    _logger.LogInformation("🗑️ Connection string cleared from memory | Database: {DatabaseId}", databaseId);
                }
            }
        }

        /// <summary>
        /// تنظيف الإدخالات المنتهية الصلاحية
        /// </summary>
        private void CleanupExpiredEntries(object? state)
        {
            lock (_lock)
            {
                var expired = _memoryCache.Where(e => e.Value.IsExpired).Select(e => e.Key).ToList();
                foreach (var key in expired)
                {
                    _memoryCache.Remove(key);
                    _logger.LogDebug("🧹 Cleaned up expired connection string | Database: {DatabaseId}", key);
                }

                if (expired.Count > 0)
                {
                    _logger.LogInformation("🧹 Cleanup complete: {Count} expired entries removed", expired.Count);
                }
            }
        }

        public void Dispose()
        {
            _cleanupTimer?.Dispose();
            lock (_lock)
            {
                _memoryCache.Clear();
                _logger.LogInformation("🧹 SecureConnectionStringService disposed - all cached data cleared");
            }
        }
    }

    /// <summary>
    /// إدخال في الذاكرة المؤقتة
    /// </summary>
    internal class SecureCacheEntry
    {
        public Guid DatabaseId { get; set; }
        public string EncryptedConnectionString { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
        public bool IsExpired => DateTime.UtcNow > ExpiresAt;
    }

    /// <summary>
    /// كائن Connection String آمن - يمسح الذاكرة عند التخلص منه
    /// </summary>
    public class SecureConnectionString : IDisposable
    {
        private readonly string _encrypted;
        private readonly ISecureConnectionStringService _service;
        private bool _disposed;

        public SecureConnectionString(string encrypted, ISecureConnectionStringService service)
        {
            _encrypted = encrypted;
            _service = service;
        }

        /// <summary>
        /// فك التشفير مؤقتاً للاستخدام
        /// </summary>
        public DecryptionResult Decrypt() => _service.Decrypt(_encrypted);

        /// <summary>
        /// التأكد من أن الـ object لا يزال صالحاً
        /// </summary>
        public bool IsValid => !_disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                // The encrypted string is just a reference, no sensitive data in memory here
                // The actual protection is in the service which uses DPAPI
            }
            GC.SuppressFinalize(this);
        }
    }
}
