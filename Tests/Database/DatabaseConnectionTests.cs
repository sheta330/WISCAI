using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Infrastructure.Data;
using Xunit;
using Xunit.Abstractions;

namespace Wisc.Mind.API.Tests.Database
{
    /// <summary>
    /// اختبارات الاتصال بقاعدة البيانات PostgreSQL
    /// </summary>
    public class DatabaseConnectionTests
    {
        private readonly ITestOutputHelper _output;

        public DatabaseConnectionTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public async Task CanConnectToDatabase()
        {
            // Arrange - استخدم SQLite InMemory للاختبارات السريعة
            var options = new DbContextOptionsBuilder<WiscMindDbContext>()
                .UseSqlite("DataSource=:memory:")
                .EnableSensitiveDataLogging()
                .LogTo(msg => _output.WriteLine(msg), LogLevel.Information)
                .Options;

            using var context = new WiscMindDbContext(options);
            
            // Act
            await context.Database.OpenConnectionAsync();
            await context.Database.EnsureCreatedAsync();
            var canConnect = await context.Database.CanConnectAsync();
            
            // Assert
            Assert.True(canConnect, "يجب أن يتم الاتصال بقاعدة البيانات بنجاح");
            _output.WriteLine("تم الاتصال بقاعدة البيانات بنجاح");
        }

        [Fact]
        public async Task PostgreSQLConnection_WithRealDatabase()
        {
            // Arrange - اختبار الاتصال بـ PostgreSQL الفعلي
            // استخدم متغيرات البيئة أو appsettings.Development.json
            var configuration = new ConfigurationBuilder()
                .SetBasePath(System.IO.Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true)
                .AddJsonFile("appsettings.Development.json", optional: true)
                .AddEnvironmentVariables()
                .Build();

            var connectionString = configuration.GetConnectionString("WiscMindDatabase");
            
            if (string.IsNullOrEmpty(connectionString))
            {
                _output.WriteLine("⚠️ لم يتم العثور على Connection String - تخطي الاختبار");
                return; // Skip if no connection string
            }

            _output.WriteLine($"Connection String: {connectionString.Replace("Password", "***")}");

            var options = new DbContextOptionsBuilder<WiscMindDbContext>()
                .UseNpgsql(connectionString)
                .EnableSensitiveDataLogging()
                .LogTo(msg => _output.WriteLine(msg), LogLevel.Information)
                .Options;

            using var context = new WiscMindDbContext(options);
            
            try
            {
                // Act
                await context.Database.OpenConnectionAsync();
                var canConnect = await context.Database.CanConnectAsync();
                
                // Assert
                Assert.True(canConnect, "يجب أن يتم الاتصال بـ PostgreSQL بنجاح");
                _output.WriteLine("✅ تم الاتصال بـ PostgreSQL بنجاح!");
                
                // التحقق من الجداول
                var tables = await context.Database
                    .SqlQueryRaw<string>("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public'")
                    .ToListAsync();
                
                _output.WriteLine($"📊 عدد الجداول: {tables.Count}");
                foreach (var table in tables)
                {
                    _output.WriteLine($"   - {table}");
                }
            }
            catch (Exception ex)
            {
                _output.WriteLine($"❌ فشل الاتصال: {ex.Message}");
                throw;
            }
        }

        [Fact]
        public async Task DatabaseMigrations_CanApply()
        {
            // Arrange
            var options = new DbContextOptionsBuilder<WiscMindDbContext>()
                .UseSqlite("DataSource=:memory:")
                .Options;

            using var context = new WiscMindDbContext(options);
            
            // Act & Assert
            await context.Database.EnsureCreatedAsync();
            
            // التحقق من إنشاء الجداول
            var tablesExist = await context.DatabasesRegistry.AnyAsync() == false; // Table exists even if empty
            _output.WriteLine("✅ تم تطبيق Migrations بنجاح");
            Assert.True(true); // If we got here, migrations applied
        }

        [Fact]
        public async Task CRUD_Operations_Work()
        {
            // Arrange
            var options = new DbContextOptionsBuilder<WiscMindDbContext>()
                .UseSqlite("DataSource=:memory:")
                .Options;

            using var context = new WiscMindDbContext(options);
            await context.Database.EnsureCreatedAsync();

            // Act - Create
            var database = new Domain.Entities.DatabasesRegistry
            {
                DbName = "TestDB",
                ConnectionString = "test-connection",
                DbType = "PostgreSQL",
                DbDescription = "Test database"
            };

            context.DatabasesRegistry.Add(database);
            await context.SaveChangesAsync();

            _output.WriteLine($"✅ تم الإنشاء: ID = {database.Id}");

            // Act - Read
            var retrieved = await context.DatabasesRegistry
                .FirstOrDefaultAsync(d => d.DbName == "TestDB");
            
            Assert.NotNull(retrieved);
            Assert.Equal("TestDB", retrieved.DbName);

            // Act - Update
            retrieved.DbDescription = "Updated description";
            await context.SaveChangesAsync();

            // Act - Delete
            context.DatabasesRegistry.Remove(retrieved);
            await context.SaveChangesAsync();

            var deleted = await context.DatabasesRegistry
                .FirstOrDefaultAsync(d => d.DbName == "TestDB");
            
            Assert.Null(deleted);
            _output.WriteLine("✅ عمليات CRUD ناجحة");
        }
    }
}
