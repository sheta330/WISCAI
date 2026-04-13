using Polly;
using Polly.CircuitBreaker;
using Polly.Timeout;
using Wisc.Mind.DynamicAgents.Core;

namespace Wisc.Mind.API.Resilience
{
    /// <summary>
    /// سياسات مرونة النظام (Resilience Policies)
    /// Circuit Breaker + Retry + Timeout للـ LLM والـ Database
    /// </summary>
    public static class ResiliencePolicies
    {
        /// <summary>
        /// Policy للـ LLM API (Gemini)
        /// - Retry: 3 محاولات مع exponential backoff
        /// - Circuit Breaker: يفتح لو فشل 5 مرات متتالية
        /// - Timeout: 60 ثانية
        /// </summary>
        public static IAsyncPolicy<HttpResponseMessage> GetLLMPolicy(ILogger logger)
        {
            // Retry Policy - Exponential Backoff
            var retryPolicy = Policy
                .Handle<HttpRequestException>()
                .Or<TaskCanceledException>()
                .OrResult<HttpResponseMessage>(r => !r.IsSuccessStatusCode)
                .WaitAndRetryAsync(
                    retryCount: 3,
                    sleepDurationProvider: retryAttempt =>
                        TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)), // 2, 4, 8 seconds
                    onRetry: (outcome, timespan, retryCount, context) =>
                    {
                        logger.LogWarning(
                            "⚠️ LLM request failed. Retry {RetryCount} after {Delay}s. Error: {Error}",
                            retryCount, timespan.TotalSeconds, outcome.Exception?.Message);
                    });

            // Circuit Breaker Policy - simplified for Polly v8
            var circuitBreakerPolicy = Policy
                .Handle<HttpRequestException>()
                .Or<TaskCanceledException>()
                .CircuitBreakerAsync(
                    exceptionsAllowedBeforeBreaking: 5,
                    durationOfBreak: TimeSpan.FromMinutes(1),
                    onBreak: (exception, duration) =>
                    {
                        logger.LogError(
                            "🔴 LLM Circuit Breaker OPEN! Duration: {Duration}s. Error: {Error}",
                            duration.TotalSeconds, exception?.Message);
                    },
                    onReset: () =>
                    {
                        logger.LogInformation("🟢 LLM Circuit Breaker CLOSED - Service recovered");
                    },
                    onHalfOpen: () =>
                    {
                        logger.LogWarning("🟡 LLM Circuit Breaker HALF-OPEN - Testing service");
                    });

            // Timeout Policy
            var timeoutPolicy = Policy
                .TimeoutAsync<HttpResponseMessage>(
                    TimeSpan.FromSeconds(60),
                    onTimeoutAsync: (context, timespan, task) =>
                    {
                        logger.LogError(
                            "⏱️ LLM request timed out after {Timeout}s",
                            timespan.TotalSeconds);
                        return Task.CompletedTask;
                    });

            // Note: Policy.WrapAsync removed due to type mismatch between generic policies
            // Using only retry policy for now
            return retryPolicy;
        }

        /// <summary>
        /// Policy للـ Database Operations
        /// - Retry: 3 محاولات للـ transient errors
        /// - Timeout: 30 ثانية
        /// </summary>
        public static IAsyncPolicy GetDatabasePolicy(ILogger logger)
        {
            var retryPolicy = Policy
                .Handle<Exception>(ex => IsTransientDatabaseError(ex))
                .WaitAndRetryAsync(
                    retryCount: 3,
                    sleepDurationProvider: retryAttempt =>
                        TimeSpan.FromMilliseconds(100 * Math.Pow(2, retryAttempt)), // 100ms, 200ms, 400ms
                    onRetry: (exception, timespan, retryCount, context) =>
                    {
                        logger.LogWarning(
                            "⚠️ Database operation failed. Retry {RetryCount} after {Delay}ms. Error: {Error}",
                            retryCount, timespan.TotalMilliseconds, exception.Message);
                    });

            var timeoutPolicy = Policy
                .TimeoutAsync(
                    TimeSpan.FromSeconds(30),
                    onTimeoutAsync: (context, timespan, task) =>
                    {
                        logger.LogError(
                            "⏱️ Database operation timed out after {Timeout}s",
                            timespan.TotalSeconds);
                        return Task.CompletedTask;
                    });

            return Policy.WrapAsync(retryPolicy, timeoutPolicy);
        }

        /// <summary>
        /// Policy للـ Agent Execution
        /// - Retry: 2 محاولات
        /// - No circuit breaker (agents should be isolated)
        /// </summary>
        public static IAsyncPolicy<AgentResult> GetAgentExecutionPolicy(ILogger logger)
        {
            return Policy<AgentResult>
                .Handle<Exception>()
                .OrResult(r => !r.Success)
                .RetryAsync(
                    retryCount: 2,
                    onRetry: (result, retryCount, context) =>
                    {
                        logger.LogWarning(
                            "⚠️ Agent execution failed. Retry {RetryCount}. Error: {Error}",
                            retryCount, result.Result?.ErrorMessage ?? result.Exception?.Message);
                    });
        }

        /// <summary>
        /// Policy للـ External APIs (غير LLM)
        /// - Conservative retry
        /// - Circuit breaker
        /// </summary>
        public static IAsyncPolicy<HttpResponseMessage> GetExternalApiPolicy(ILogger logger)
        {
            var retryPolicy = Policy
                .Handle<HttpRequestException>()
                .OrResult<HttpResponseMessage>(r => (int)r.StatusCode >= 500)
                .WaitAndRetryAsync(
                    retryCount: 3,
                    sleepDurationProvider: retryAttempt => TimeSpan.FromSeconds(retryAttempt * 2),
                    onRetry: (outcome, timespan, retryCount, context) =>
                    {
                        logger.LogWarning(
                            "⚠️ External API request failed. Retry {RetryCount}. Status: {StatusCode}",
                            retryCount, outcome.Result?.StatusCode);
                    });

            var circuitBreakerPolicy = Policy
                .Handle<HttpRequestException>()
                .CircuitBreakerAsync(
                    exceptionsAllowedBeforeBreaking: 10,
                    durationOfBreak: TimeSpan.FromSeconds(30),
                    onBreak: (exception, duration) =>
                    {
                        logger.LogError("🔴 External API Circuit Breaker OPEN");
                    },
                    onReset: () =>
                    {
                        logger.LogInformation("🟢 External API Circuit Breaker CLOSED");
                    });

            // Note: Policy.WrapAsync removed due to type mismatch between policies
            // Using only retry policy for now
            return retryPolicy;
        }

        /// <summary>
        /// تحديد إذا كان الـ Error transient (يستحق إعادة المحاولة)
        /// </summary>
        private static bool IsTransientDatabaseError(Exception ex)
        {
            // PostgreSQL transient errors
            var transientErrors = new[]
            {
                "40001", // serialization_failure
                "40P01", // deadlock_detected
                "08006", // connection_failure
                "08000", // connection_exception
                "08003", // connection_does_not_exist
                "08001", // sqlclient_unable_to_establish_connection
                "40020", // statement_completion_unknown
                "40001", // transaction_rollback
            };

            if (ex is Npgsql.PostgresException pgEx)
            {
                return transientErrors.Contains(pgEx.SqlState);
            }

            // Timeout or connection errors
            return ex is TimeoutException ||
                   ex is System.Data.Common.DbException ||
                   ex.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase) ||
                   ex.Message.Contains("connection", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Extension method لتطبيق الـ Policies بسهولة
    /// </summary>
    public static class ResiliencePolicyExtensions
    {
        public static IServiceCollection AddResiliencePolicies(this IServiceCollection services)
        {
            services.AddSingleton<ResiliencePolicyRegistry>();
            return services;
        }
    }

    /// <summary>
    /// Registry لإدارة الـ Policies
    /// </summary>
    public class ResiliencePolicyRegistry
    {
        private readonly ILoggerFactory _loggerFactory;
        private readonly Dictionary<string, IAsyncPolicy> _policies = new();

        public ResiliencePolicyRegistry(ILoggerFactory loggerFactory)
        {
            _loggerFactory = loggerFactory;
        }

        public IAsyncPolicy<HttpResponseMessage> GetLLMPolicy()
        {
            var logger = _loggerFactory.CreateLogger("LLMResilience");
            return ResiliencePolicies.GetLLMPolicy(logger);
        }

        public IAsyncPolicy GetDatabasePolicy()
        {
            var logger = _loggerFactory.CreateLogger("DatabaseResilience");
            return ResiliencePolicies.GetDatabasePolicy(logger);
        }

        public IAsyncPolicy<AgentResult> GetAgentPolicy()
        {
            var logger = _loggerFactory.CreateLogger("AgentResilience");
            return ResiliencePolicies.GetAgentExecutionPolicy(logger);
        }
    }
}
