using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Wisc.Mind.Application.Services;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.Application.Factories
{
    /// <summary>
    /// WISC Mind Database Factory - Self-contained database management
    /// Creates WISC_MINED database if not exists, deploys schema automatically
    /// </summary>
    public class WiscMindDbContextFactory
    {
        private readonly string _connectionString;
        private readonly ILoggerFactory _loggerFactory;
        private readonly string _databaseName;

        /// <summary>
        /// Creates factory with connection string
        /// Default database name: WISC_MINED
        /// </summary>
        public WiscMindDbContextFactory(string connectionString, ILoggerFactory? loggerFactory = null)
        {
            _loggerFactory = loggerFactory ?? LoggerFactory.Create(builder => builder.AddConsole());
            _connectionString = connectionString;
            
            // Extract database name from connection string or use default
            _databaseName = ExtractDatabaseName(connectionString) ?? "WISC_MINED";
        }

        /// <summary>
        /// Initialize database: Create if not exists + Deploy schema
        /// Call this once at application startup
        /// </summary>
        public async Task<WiscMindDbContext> InitializeAsync(bool deploySchema = true)
        {
            var logger = _loggerFactory.CreateLogger<WiscMindDbContextFactory>();
            
            logger.LogInformation("Initializing WISC Mind database: {DatabaseName}", _databaseName);

            // Step 1: Ensure database exists
            await EnsureDatabaseExistsAsync(logger);

            // Step 2: Create DbContext
            var context = CreateContext();

            // Step 3: Deploy schema if requested
            if (deploySchema)
            {
                await DeploySchemaAsync(context, logger);
            }

            logger.LogInformation("WISC Mind database initialized successfully");
            return context;
        }

        /// <summary>
        /// Create DbContext without initialization (for existing databases)
        /// </summary>
        public WiscMindDbContext CreateContext()
        {
            var optionsBuilder = new DbContextOptionsBuilder<WiscMindDbContext>();
            optionsBuilder.UseNpgsql(_connectionString);
            optionsBuilder.UseLoggerFactory(_loggerFactory);
            
            return new WiscMindDbContext(optionsBuilder.Options);
        }

        /// <summary>
        /// Check if database exists, create if not
        /// </summary>
        private async Task EnsureDatabaseExistsAsync(ILogger logger)
        {
            // Parse connection string to get server connection (without database)
            var builder = new NpgsqlConnectionStringBuilder(_connectionString);
            var targetDatabase = builder.Database;
            
            if (string.IsNullOrEmpty(targetDatabase))
            {
                targetDatabase = "WISC_MINED";
                builder.Database = targetDatabase;
            }

            // Create server-only connection string
            var serverConnectionString = new NpgsqlConnectionStringBuilder(builder.ConnectionString)
            {
                Database = "postgres" // Connect to default postgres database
            }.ToString();

            try
            {
                using var conn = new NpgsqlConnection(serverConnectionString);
                await conn.OpenAsync();

                // Check if database exists
                await using var checkCmd = new NpgsqlCommand(
                    "SELECT 1 FROM pg_database WHERE datname = @dbname", conn);
                checkCmd.Parameters.AddWithValue("dbname", targetDatabase);
                
                var exists = await checkCmd.ExecuteScalarAsync();

                if (exists == null)
                {
                    logger.LogInformation("Database '{Database}' does not exist. Creating...", targetDatabase);
                    
                    // Create database
                    await using var createCmd = new NpgsqlCommand(
                        $"CREATE DATABASE \"{targetDatabase}\" ENCODING = 'UTF8'", conn);
                    await createCmd.ExecuteNonQueryAsync();
                    
                    logger.LogInformation("Database '{Database}' created successfully", targetDatabase);
                }
                else
                {
                    logger.LogDebug("Database '{Database}' already exists", targetDatabase);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to ensure database exists: {Database}", targetDatabase);
                throw;
            }
        }

        /// <summary>
        /// Deploy WISC schema to database
        /// </summary>
        private async Task DeploySchemaAsync(WiscMindDbContext context, ILogger logger)
        {
            var deployer = new DatabaseDeploymentService(
                _loggerFactory.CreateLogger<DatabaseDeploymentService>());
            
            var result = await deployer.DeployAsync(_connectionString);
            
            if (!result.Success)
            {
                throw new Exception($"Schema deployment failed: {result.Message}");
            }

            logger.LogInformation("Schema deployed: {Message}", result.Message);
        }

        /// <summary>
        /// Test connection to database
        /// </summary>
        public async Task<bool> TestConnectionAsync()
        {
            try
            {
                using var conn = new NpgsqlConnection(_connectionString);
                await conn.OpenAsync();
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Get current database name
        /// </summary>
        public string GetDatabaseName() => _databaseName;

        /// <summary>
        /// Extract database name from connection string
        /// </summary>
        private string? ExtractDatabaseName(string connectionString)
        {
            try
            {
                var builder = new NpgsqlConnectionStringBuilder(connectionString);
                return builder.Database;
            }
            catch
            {
                return null;
            }
        }
    }
}
