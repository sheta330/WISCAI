using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.API.Tests.Fixtures
{
    /// <summary>
    /// Factory مخصصة لاختبار الـ API مع إعدادات مخصصة
    /// </summary>
    public class CustomWebApplicationFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                // استبدال DbContext الحقيقي بـ InMemory
                var descriptor = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<WiscMindDbContext>));
                
                if (descriptor != null)
                {
                    services.Remove(descriptor);
                }

                services.AddDbContext<WiscMindDbContext>(options =>
                {
                    options.UseSqlite("DataSource=:memory:");
                });

                // تقليل مستوى الـ Logging
                services.AddLogging(logging =>
                {
                    logging.SetMinimumLevel(LogLevel.Warning);
                });
            });

            builder.UseEnvironment("Testing");
        }
    }
}
