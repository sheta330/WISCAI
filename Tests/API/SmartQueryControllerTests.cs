using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using Xunit.Abstractions;

namespace Wisc.Mind.API.Tests.API
{
    /// <summary>
    /// اختبارات API Controller - SmartQuery
    /// </summary>
    public class SmartQueryControllerTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly WebApplicationFactory<Program> _factory;
        private readonly ITestOutputHelper _output;
        private readonly HttpClient _client;

        public SmartQueryControllerTests(WebApplicationFactory<Program> factory, ITestOutputHelper output)
        {
            _factory = factory;
            _output = output;
            _client = factory.CreateClient();
        }

        [Fact]
        public async Task HealthCheck_ReturnsOk()
        {
            // Act
            var response = await _client.GetAsync("/health");
            
            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            _output.WriteLine("✅ Health Check API يعمل");
        }

        [Fact]
        public async Task SwaggerUI_ReturnsOk()
        {
            // Act
            var response = await _client.GetAsync("/swagger");
            
            // Assert
            Assert.True(response.StatusCode == HttpStatusCode.OK || 
                       response.StatusCode == HttpStatusCode.MovedPermanently ||
                       response.StatusCode == HttpStatusCode.Redirect);
            _output.WriteLine("✅ Swagger UI متاح");
        }

        [Fact]
        public async Task SmartQuery_MockEndpoint_ReturnsSuccess()
        {
            // Arrange
            var request = new
            {
                userRequest = "رصيد العميل أحمد"
            };

            // Act
            var response = await _client.PostAsJsonAsync("/api/smartquery/test-mock", request);
            
            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            
            var content = await response.Content.ReadAsStringAsync();
            _output.WriteLine($"Response: {content}");
            
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            
            Assert.True(root.GetProperty("success").GetBoolean());
            Assert.NotNull(root.GetProperty("sessionId"));
            
            _output.WriteLine("✅ SmartQuery Mock API يعمل");
        }

        [Fact]
        public async Task SmartQuery_QueryEndpoint_ValidatesConnectionString()
        {
            // Arrange - Connection String فارغ
            var request = new
            {
                connectionString = "",
                databaseType = "sqlserver",
                userRequest = "test"
            };

            // Act
            var response = await _client.PostAsJsonAsync("/api/smartquery/query", request);
            
            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            
            var content = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(content);
            
            Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
            _output.WriteLine("✅ التحقق من Connection String يعمل");
        }

        [Fact]
        public async Task SmartQuery_QueryEndpoint_ValidatesDatabaseType()
        {
            // Arrange - نوع داتا بيز غير مدعوم
            var request = new
            {
                connectionString = "test",
                databaseType = "mongodb",
                userRequest = "test"
            };

            // Act
            var response = await _client.PostAsJsonAsync("/api/smartquery/query", request);
            
            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            _output.WriteLine("✅ التحقق من نوع قاعدة البيانات يعمل");
        }

        [Fact]
        public async Task SmartQuery_TestConnection_ReturnsErrorForInvalidConnection()
        {
            // Arrange - Connection String غير صالح
            var request = new
            {
                connectionString = "Server=invalid;Database=test;User Id=test;Password=test;",
                databaseType = "sqlserver"
            };

            // Act
            var response = await _client.PostAsJsonAsync("/api/smartquery/test-connection", request);
            
            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            
            var content = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(content);
            
            // يجب أن يرجع Success = false لـ Connection غير صالح
            Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
            _output.WriteLine("✅ اختبار الاتصال بـ Connection غير صالح يعمل");
        }
    }
}
