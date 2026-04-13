using Wisc.Mind.Domain.Entities;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// خدمة مزامنة Metadata من قواعد البيانات الخارجية
    /// تقوم بسحب Schema (الجداول، الأعمدة، العلاقات) وتخزينها محلياً
    /// </summary>
    public interface IMetadataSyncService
    {
        /// <summary>
        /// مزامنة Schema من Connection String جديد
        /// </summary>
        /// <param name="connectionString">Connection String لقاعدة البيانات</param>
        /// <param name="dbType">نوع القاعدة (sqlserver/oracle)</param>
        /// <param name="dbName">اسم وصفي للقاعدة</param>
        /// <param name="dbDescription">وصف اختياري</param>
        /// <returns>DatabaseId للقاعدة المضافة</returns>
        Task<Guid> SyncSchemaAsync(
            string connectionString, 
            string dbType, 
            string dbName,
            string? dbDescription = null);

        /// <summary>
        /// تحديث Schema لقاعدة موجودة
        /// </summary>
        /// <param name="databaseId">معرف القاعدة</param>
        /// <returns>true إذا تم التحديث بنجاح</returns>
        Task<bool> RefreshSchemaAsync(Guid databaseId);

        /// <summary>
        /// الحصول على معلومات قاعدة البيانات
        /// </summary>
        Task<DatabasesRegistry?> GetDatabaseAsync(Guid databaseId);

        /// <summary>
        /// قائمة جميع قواعد البيانات المسجلة
        /// </summary>
        Task<List<DatabasesRegistry>> GetAllDatabasesAsync();

        /// <summary>
        /// حذف قاعدة بيانات وكل Metadata المرتبطة
        /// </summary>
        Task<bool> DeleteDatabaseAsync(Guid databaseId);

        /// <summary>
        /// Get all tables for a specific database
        /// </summary>
        Task<List<DatabaseTable>> GetDatabaseTablesAsync(Guid databaseId);
    }
}
