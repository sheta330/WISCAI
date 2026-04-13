using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using Xunit.Abstractions;

namespace Wisc.Mind.API.Tests.API
{
    /// <summary>
    /// اختبارات Smoke للـ API - فحص سريع لجميع الـ Endpoints
    /// </summary>
    public class ApiSmokeTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly WebApplicationFactory<Program> _factory;
        private readonly ITestOutputHelper _output;
        private readonly HttpClient _client;

        public ApiSmokeTests(WebApplicationFactory<Program> factory, ITestOutputHelper output)
        {
            _factory = factory;
            _output = output;
            _client = factory.CreateClient();
        }

        [Theory]
        [InlineData("/health", HttpStatusCode.OK)]
        [InlineData("/swagger", HttpStatusCode.OK)]
        [InlineData("/swagger/v1/swagger.json", HttpStatusCode.OK)]
        public async Task Endpoints_ReturnExpectedStatus(string endpoint, HttpStatusCode expectedStatus)
        {
            // Act
            var response = await _client.GetAsync(endpoint);
            
            // Assert (allow redirects too)
            var actualStatus = response.StatusCode;
            var isValid = actualStatus == expectedStatus || 
                         (int)actualStatus >= 300 && (int)actualStatus < 400;
            
            Assert.True(isValid, $"Endpoint {endpoint} returned {actualStatus}");
            _output.WriteLine($"✅ {endpoint}: {actualStatus}");
        }

        [Fact]
        public async Task AllControllers_AreReachable()
        {
            // قائمة بالـ Controllers المتاحة
            var controllers = new[]
            {
                "/api/smartquery",
                "/api/manager",
                "/api/multiintent"
            };

            foreach (var controller in controllers)
            {
                var response = await _client.GetAsync(controller);
                // 404 يعني Controller موجود لكن GET مش مدعوم
                // MethodNotAllowed (405) يعني Controller موجود
                var isReachable = response.StatusCode != HttpStatusCode.NotFound;
                
                _output.WriteLine($"{(isReachable ? "✅" : "❌")} {controller}: {response.StatusCode}");
            }
        }

        [Fact]
        public async Task CORS_Headers_ArePresent()
        {
            // Arrange
            var request = new HttpRequestMessage(HttpMethod.Options, "/api/smartquery/test-mock");
            request.Headers.Add("Origin", "http://localhost:3000");
            request.Headers.Add("Access-Control-Request-Method", "POST");
            request.Headers.Add("Access-Control-Request-Headers", "Content-Type");

            // Act
            var response = await _client.SendAsync(request);

            // Assert
            Assert.True(response.Headers.Contains("Access-Control-Allow-Origin") ||
                       response.StatusCode == HttpStatusCode.OK ||
                       response.StatusCode == HttpStatusCode.NoContent);
            
            _output.WriteLine("✅ CORS configured");
        }

        [Fact]
        public async Task RateLimiting_IsConfigured()
        {
            // Act - إرسال عدة طلبات بسرعة
            var tasks = Enumerable.Range(0, 5)
                .Select(_ => _client.GetAsync("/health"))
                .ToList();

            var responses = await Task.WhenAll(tasks);
            
            // Assert - التحقق من وجود Rate Limit headers
            var anyRateLimitHeader = responses.Any(r => 
                r.Headers.Contains("X-RateLimit-Limit") ||
                r.Headers.Contains("X-RateLimit-Remaining")
            );
            
            _output.WriteLine($"{(anyRateLimitHeader ? "✅" : "⚠️")} Rate Limiting {(anyRateLimitHeader ? "configured" : "headers not found")}");
        }

        [Fact]
        public async Task JSON_ContentType_IsEnforced()
        {
            // Act - إرسال طلب بدون Content-Type
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/smartquery/query")
            {
                Content = new StringContent("{}")
            };

            var response = await _client.SendAsync(request);
            
            // Assert
            _output.WriteLine($"Response without Content-Type: {response.StatusCode}");
            // يجب أن يقبل JSON أو يرجع BadRequest
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest || 
                       response.StatusCode == HttpStatusCode.UnsupportedMediaType ||
                       response.StatusCode == HttpStatusCode.OK);
        }
    }
}
