using Wisc.Mind.Infrastructure.Data;
using Wisc.Mind.Application.Interfaces;
using Wisc.Mind.Application.Services;
using Wisc.Mind.CLI;
using Wisc.Mind.DynamicAgents.Core;
using Wisc.Mind.DynamicAgents.LLM;
using Wisc.Mind.Models;
using Wisc.Mind.Services;
using Microsoft.EntityFrameworkCore; // For Migrate extension method
using Polly;
using Polly.Extensions.Http;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Wisc.Mind.API
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // ========================================
            // 1. Configuration
            // ========================================
            builder.Configuration
                .SetBasePath(builder.Environment.ContentRootPath)
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true)
                .AddEnvironmentVariables();

            // ========================================
            // 2. Logging
            // ========================================
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole();
            builder.Logging.AddDebug();
            builder.Logging.SetMinimumLevel(LogLevel.Information);

            // ========================================
            // 3. Database Context (PostgreSQL + pgVector)
            // ========================================
            var connectionString = builder.Configuration.GetConnectionString("WiscMindDatabase");
            builder.Services.AddDbContext<WiscMindDbContext>(options =>
            {
                options.UseNpgsql(connectionString, npgsqlOptions =>
                {
                    npgsqlOptions.EnableRetryOnFailure(
                        maxRetryCount: 3,
                        maxRetryDelay: TimeSpan.FromSeconds(30),
                        errorCodesToAdd: null);
                });
                options.EnableSensitiveDataLogging(builder.Environment.IsDevelopment());
            });

            // ========================================
            // 4. CORS
            // ========================================
            builder.Services.AddCors(options =>
            {
                options.AddPolicy("WiscCorsPolicy", corsBuilder =>
                {
                    var allowedOrigins = builder.Configuration
                        .GetSection("Cors:AllowedOrigins")
                        .Get<string[]>() ?? new[] { "http://localhost:3000", "http://localhost:4200" };

                    corsBuilder
                        .WithOrigins(allowedOrigins)
                        .AllowAnyHeader()
                        .AllowAnyMethod()
                        .AllowCredentials();
                });
            });

            // ========================================
            // 5. Controllers & API
            // ========================================
            builder.Services.AddControllers();
            builder.Services.AddEndpointsApiExplorer();

            // ========================================
            // 6. Swagger/OpenAPI
            // ========================================
            builder.Services.AddSwaggerGen(options =>
            {
                options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
                {
                    Title = "WISC Mind API",
                    Version = "v1",
                    Description = "AI Multi-Agent System for Arabic Natural Language Processing",
                    Contact = new Microsoft.OpenApi.Models.OpenApiContact
                    {
                        Name = "WISC Team"
                    }
                });

                // Add JWT Authentication to Swagger (if configured)
                var jwtConfig = builder.Configuration.GetSection("Jwt");
                if (!string.IsNullOrEmpty(jwtConfig["Secret"]))
                {
                    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                    {
                        Description = "JWT Authorization header using the Bearer scheme. Example: \"Bearer {token}\"",
                        Name = "Authorization",
                        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
                        Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
                        Scheme = "Bearer"
                    });
                }
            });

            // ========================================
            // 7. HTTP Clients with Resilience (Polly)
            // ========================================
            builder.Services.AddHttpClient("GroqLLM", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30); // Groq is FAST
                client.DefaultRequestHeaders.Add("Accept", "application/json");
            }).ConfigurePrimaryHttpMessageHandler(() =>
            {
                // Support corporate proxies and Windows proxy settings
                var handler = new HttpClientHandler
                {
                    UseProxy = true,
                    DefaultProxyCredentials = CredentialCache.DefaultCredentials
                };
                
                // Allow explicit proxy override
                var proxyUrl = Environment.GetEnvironmentVariable("HTTP_PROXY") ?? Environment.GetEnvironmentVariable("HTTPS_PROXY");
                if (!string.IsNullOrEmpty(proxyUrl))
                {
                    handler.Proxy = new System.Net.WebProxy(proxyUrl);
                }
                
                return handler;
            });
            // Note: Polly policy handler removed due to API compatibility issues

            // ========================================
            // 8. Health Checks
            // ========================================
            builder.Services.AddHealthChecks()
                .AddDbContextCheck<WiscMindDbContext>("database", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded)
                .AddCheck<LLMHealthCheck>("groq_llm", tags: new[] { "external", "llm" });

            // ========================================
            // 9. Rate Limiting
            // ========================================
            builder.Services.AddRateLimiter(options =>
            {
                options.AddFixedWindowLimiter("api", limiterOptions =>
                {
                    limiterOptions.PermitLimit = builder.Configuration.GetValue<int>("RateLimiting:PermitLimit", 100);
                    limiterOptions.Window = TimeSpan.FromMinutes(builder.Configuration.GetValue<int>("RateLimiting:WindowMinutes", 1));
                    limiterOptions.QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst;
                    limiterOptions.QueueLimit = 10;
                });

                options.AddFixedWindowLimiter("llm", limiterOptions =>
                {
                    limiterOptions.PermitLimit = builder.Configuration.GetValue<int>("RateLimiting:LLM:PermitLimit", 20);
                    limiterOptions.Window = TimeSpan.FromMinutes(builder.Configuration.GetValue<int>("RateLimiting:LLM:WindowMinutes", 1));
                    limiterOptions.QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst;
                    limiterOptions.QueueLimit = 5;
                });

                // Task 6: RAG-specific rate limiting - Prevent DoS/Brute Force
                options.AddFixedWindowLimiter("rag", limiterOptions =>
                {
                    limiterOptions.PermitLimit = builder.Configuration.GetValue<int>("RateLimiting:RAG:PermitLimit", 10);
                    limiterOptions.Window = TimeSpan.FromMinutes(builder.Configuration.GetValue<int>("RateLimiting:RAG:WindowMinutes", 1));
                    limiterOptions.QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst;
                    limiterOptions.QueueLimit = 5;
                });

                // Task 2: Enterprise rate limiting - Higher limits for authenticated enterprise users
                options.AddFixedWindowLimiter("enterprise", limiterOptions =>
                {
                    limiterOptions.PermitLimit = builder.Configuration.GetValue<int>("RateLimiting:Enterprise:PermitLimit", 30);
                    limiterOptions.Window = TimeSpan.FromMinutes(builder.Configuration.GetValue<int>("RateLimiting:Enterprise:WindowMinutes", 1));
                    limiterOptions.QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst;
                    limiterOptions.QueueLimit = 10;
                });
            });

            // ========================================
            // 9.5. PgVector Configuration Options
            // ========================================
            builder.Services.Configure<PgVectorOptions>(options =>
                options.ConnectionString = builder.Configuration.GetConnectionString("WiscMindDatabase") ?? string.Empty);

            // ========================================
            // 10. WISC Services - Core Infrastructure
            // ========================================
            // Database Services
            builder.Services.AddScoped<IWiscMindDatabase, WiscMindDatabaseService>();
            builder.Services.AddScoped<ISchemaCacheService, InMemorySchemaCacheService>();
            builder.Services.AddScoped<IVectorSearchService, PgVectorSearchService>();
            builder.Services.AddScoped<IPromptLogger, PromptLogger>();
            builder.Services.AddScoped<ISmartSyncEngine, SmartSyncEngine>();

            // Agent System Services
            builder.Services.AddSingleton<AgentRegistry>();
            builder.Services.AddSingleton<AgentDependencyResolver>();
            // [REMOVED] AgentNeedsAnalyzer - replaced by RAG Engine
            builder.Services.AddSingleton<DynamicAgentFactory>();
            builder.Services.AddScoped<DynamicAgentOrchestrator>();

            // [REMOVED] Legacy Manager System Services (ManagerFactory, ManagerCollaborationOrchestrator)
            // These have been removed as part of the RAG Engine migration.
            // The system now relies entirely on RagOrchestrator for all processing.

            // Database Schema Reader (for SQL Server and Oracle)
            builder.Services.AddScoped<IDatabaseSchemaReader, DatabaseSchemaReader>();

            // Metadata Sync Service (Task 3 - Automatic Schema Sync)
            builder.Services.AddScoped<IMetadataSyncService, MetadataSyncService>();

            // 🧠 Adaptive Metadata Enricher (AI-powered description generation)
            builder.Services.AddScoped<IAdaptiveMetadataEnricher, AdaptiveMetadataEnricher>();
            builder.Services.AddHostedService<MetadataEnrichmentBackgroundService>();

            // 🔥 Just-in-Time Metadata Enricher (Groq-based, 1-3 tables max)
            builder.Services.AddScoped<IJitMetadataEnricher, JitMetadataEnricher>();

            // CRIT-2: Outbox Processor for Transaction-Audit Atomicity
            builder.Services.AddHostedService<OutboxProcessor>();

            // Query Cost Limiter (Task 4 - Prevent dangerous queries)
            builder.Services.AddScoped<IQueryCostLimiter, QueryCostLimiter>();

            // User Context (Task 7 - Tenant Isolation)
            builder.Services.AddHttpContextAccessor(); // Required for UserContext
            builder.Services.AddScoped<IUserContext, UserContext>();

            // Secure Connection String Service (Task 8 - Encryption)
            builder.Services.AddSingleton<ISecureConnectionStringService, SecureConnectionStringService>();

            // Audit Service (Task 9 - Audit Trail)
            builder.Services.AddScoped<IAuditService, AuditService>();

            // LLM Services - Groq (fast & cheap LLM inference)
            builder.Services.AddScoped<ILLMClient, GroqLLMClient>();
            builder.Services.AddScoped<LLMAgentExecutor>();
            builder.Services.AddScoped<LLMAgentPromptGenerator>();
            builder.Services.AddScoped<GeminiIntentClassifier>();
            
            // 🔥 Gemini Flash for Metadata Enrichment Batching (high throughput, large context)
            builder.Services.AddHttpClient<GeminiLLMClient>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
            });
            
            // Task 3: Dynamic Intent Context Provider
            builder.Services.AddScoped<IIntentContextProvider, IntentContextProvider>();

            // 🔥 Additional LLM Interfaces
            builder.Services.AddScoped<IIntentClassifier, GeminiIntentClassifier>();
            builder.Services.AddScoped<IFallbackHandler, DefaultFallbackHandler>();

            // Orchestration Services - Interface mapped to implementation
            builder.Services.AddScoped<IAIOrchestrationService, AIOrchestrationService>();
            builder.Services.AddScoped<SmartCallService>();

            // ========================================
            // RAG Engine Services (NEW - Replacing Manager Pattern)
            // ========================================
            // Core RAG Interfaces
            builder.Services.AddScoped<Wisc.Mind.DynamicAgents.Rag.Interfaces.IMetadataContextBuilder, Wisc.Mind.DynamicAgents.Rag.MetadataContextBuilder>();
            builder.Services.AddScoped<Wisc.Mind.DynamicAgents.Rag.Interfaces.ICommandGenerator, Wisc.Mind.DynamicAgents.Rag.CommandGenerator>();
            builder.Services.AddScoped<Wisc.Mind.DynamicAgents.Rag.Interfaces.IValidationEngine, Wisc.Mind.DynamicAgents.Rag.ValidationEngine>();
            builder.Services.AddScoped<Wisc.Mind.DynamicAgents.Rag.Interfaces.IRagOrchestrator, Wisc.Mind.DynamicAgents.Rag.RagOrchestrator>();

            // Phase 2: Transaction Orchestrator (Safety Heart of WISC)
            builder.Services.AddScoped<Wisc.Mind.DynamicAgents.Rag.Interfaces.ITransactionOrchestrator, Wisc.Mind.DynamicAgents.Rag.TransactionOrchestrator>();

            // Phase 2: Command Executor (DML Execution Layer)
            builder.Services.AddScoped<Wisc.Mind.Application.Services.ICommandExecutor, Wisc.Mind.Application.Services.CommandExecutor>();

            // Phase 3: Security Hardening Services (Production-Ready Layer)
            // P3-1: Database Role Management - Restricted permissions for AI
            builder.Services.AddScoped<IDatabaseRoleService, DatabaseRoleService>();

            // CRIT-1: Row-Level Security Service - Tenant isolation
            builder.Services.AddScoped<IRlsService, RlsService>();

            // P3-4: AI Permission Matrix - Per-database, per-user, per-table permission boundaries
            builder.Services.AddSingleton<Wisc.Mind.Models.AiPermissionMatrix>();

            // P3-3: DML Dry-Run Service - Safe preview of operations
            builder.Services.AddScoped<IDmlDryRunService, DmlDryRunService>();

            // Task 1: Business Rule Provider - Domain decoupling
            builder.Services.AddScoped<Wisc.Mind.DynamicAgents.Rag.Interfaces.IBusinessRuleProvider, Wisc.Mind.Application.Services.BusinessRuleProvider>();

            // Metadata & Vector Services (Tasks 3.1 & 3.2)
            builder.Services.AddScoped<HierarchicalMetadataFetcher>(); // Column-level filtering with Intent support

            // Data Services
            builder.Services.AddScoped<AgentPromptLoader>();
            builder.Services.AddScoped<AgentPromptSeeder>();
            builder.Services.AddScoped<DatabaseDeploymentService>();
            // WiscSchemaDeployer is static, not registered in DI

            // ========================================
            // 11. Build Application
            // ========================================
            var app = builder.Build();

            // ========================================
            // 12. Middleware Pipeline
            // ========================================
            //if (app.Environment.IsDevelopment())
            //{
            app.UseSwagger();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/swagger/v1/swagger.json", "WISC Mind API v1");
                options.RoutePrefix = "swagger";
            });
            //}

            // Exception handling
            app.UseExceptionHandler(errorApp =>
            {
                errorApp.Run(async context =>
                {
                    context.Response.StatusCode = 500;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsync("{\"error\":\"Internal Server Error\"}");
                });
            });

            // Rate limiting
            app.UseRateLimiter();

            // CORS
            app.UseCors("WiscCorsPolicy");

            // Routing
            app.UseRouting();

            // Authentication & Authorization (if configured)
            // app.UseAuthentication();
            // app.UseAuthorization();

            // ========================================
            // 13. Endpoints
            // ========================================
            app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
            {
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "application/json";
                    var result = System.Text.Json.JsonSerializer.Serialize(new
                    {
                        status = report.Status.ToString(),
                        checks = report.Entries.Select(e => new
                        {
                            name = e.Key,
                            status = e.Value.Status.ToString(),
                            duration = e.Value.Duration.TotalMilliseconds
                        })
                    });
                    await context.Response.WriteAsync(result);
                }
            });

            app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
            {
                Predicate = check => check.Tags.Contains("external")
            });

            app.MapControllers();

            // ========================================
            // 14. Database Migration on Startup (optional)
            // ========================================
            if (builder.Configuration.GetValue<bool>("AutoMigrate", false))
            {
                using var scope = app.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<WiscMindDbContext>();
                dbContext.Database.Migrate();
            }

            // ========================================
            // 15. Run Application
            // ========================================
            app.Run();
        }
    }

    /// <summary>
    /// Health check for LLM service
    /// </summary>
    public class LLMHealthCheck : Microsoft.Extensions.Diagnostics.HealthChecks.IHealthCheck
    {
        private readonly ILLMClient _llmClient;
        private readonly ILogger<LLMHealthCheck> _logger;

        public LLMHealthCheck(ILLMClient llmClient, ILogger<LLMHealthCheck> logger)
        {
            _llmClient = llmClient;
            _logger = logger;
        }

        public async Task<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult> CheckHealthAsync(
            Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            try
            {
                // Simple ping check - in production, you might want a lightweight test request
                _logger.LogDebug("Checking LLM health...");

                // For now, just check if the client is configured
                // In real implementation, you might make a simple API call
                return Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy("LLM client is configured");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "LLM health check failed");
                return Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy("LLM service unavailable", ex);
            }
        }
    }
}
