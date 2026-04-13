using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Application.Services;

namespace Wisc.Mind.CLI
{
    /// <summary>
    /// Simple CLI tool to deploy WISC schema to any PostgreSQL database
    /// Usage: WiscDeploy "Host=localhost;Database=wisc;Username=postgres;Password=secret"
    /// </summary>
    public static class WiscSchemaDeployer
    {
        /// <summary>
        /// Deploy WISC schema with connection string
        /// </summary>
        public static async Task DeployAsync(string connectionString, string? scriptsDirectory = null)
        {
            // Setup logging
            using var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
            var logger = loggerFactory.CreateLogger<DatabaseDeploymentService>();

            Console.WriteLine("═══════════════════════════════════════════════════");
            Console.WriteLine("  WISC Database Schema Deployer");
            Console.WriteLine("═══════════════════════════════════════════════════");
            Console.WriteLine();

            // Detect scripts directory
            var detectedDir = scriptsDirectory ?? DetectScriptsDirectory();
            Console.WriteLine($"📁 Scripts Directory: {detectedDir}");
            Console.WriteLine($"🔗 Connection: {MaskConnectionString(connectionString)}");
            Console.WriteLine();

            // Deploy
            var deployer = new DatabaseDeploymentService(logger);
            var result = await deployer.DeployAsync(connectionString, detectedDir);

            // Show results
            Console.WriteLine();
            Console.WriteLine("═══════════════════════════════════════════════════");
            Console.WriteLine("  Deployment Results");
            Console.WriteLine("═══════════════════════════════════════════════════");

            foreach (var step in result.Steps)
            {
                Console.WriteLine(step);
            }

            Console.WriteLine();
            Console.WriteLine($"⏱️  Execution Time: {result.ExecutionTimeMs}ms");
            Console.WriteLine($"📊 Status: {(result.Success ? "✅ SUCCESS" : "❌ FAILED")}");
            
            if (!result.Success)
            {
                Console.WriteLine();
                Console.WriteLine($"❌ Error: {result.Message}");
                if (result.Error != null)
                {
                    Console.WriteLine($"🔍 Details: {result.Error}");
                }
                Environment.Exit(1);
            }
            else
            {
                Console.WriteLine();
                Console.WriteLine("✅ WISC schema deployed successfully!");
                Console.WriteLine();
                Console.WriteLine("📋 Tables created:");
                Console.WriteLine("   • DatabasesRegistry");
                Console.WriteLine("   • DatabaseTables");
                Console.WriteLine("   • TableColumns");
                Console.WriteLine("   • TableRelationships");
                Console.WriteLine("   • AgentPrompts (7 agents loaded)");
                Console.WriteLine("   • SemanticSearchIndex");
                Console.WriteLine("   • AiSessions");
                Console.WriteLine("   • AgentInteractions");
                Console.WriteLine("   • ExecutionLogs");
                Console.WriteLine("   • UserAccessControl");
                Console.WriteLine("   • BusinessRules");
                Console.WriteLine("   • LearningRepo");
            }
        }

        /// <summary>
        /// Test connection only (no deployment)
        /// </summary>
        public static async Task TestConnectionAsync(string connectionString)
        {
            using var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
            var logger = loggerFactory.CreateLogger<DatabaseDeploymentService>();

            Console.WriteLine("Testing database connection...");
            
            var deployer = new DatabaseDeploymentService(logger);
            await deployer.TestConnectionAsync(connectionString);
            
            Console.WriteLine("✅ Connection successful!");
        }

        private static string DetectScriptsDirectory()
        {
            // Try to find the Src directory
            var currentDir = Directory.GetCurrentDirectory();
            var possiblePaths = new[]
            {
                Path.Combine(currentDir, "Src"),
                Path.Combine(currentDir, "..", "Src"),
                Path.Combine(currentDir, "..", "..", "Src"),
                Path.Combine(currentDir, "WISC", "AI", "Src"),
                "d:\\WISC\\AI\\Src" // Windows absolute path
            };

            foreach (var path in possiblePaths)
            {
                var fullPath = Path.GetFullPath(path);
                if (Directory.Exists(fullPath))
                {
                    return fullPath;
                }
            }

            return "Src"; // Default fallback
        }

        private static string MaskConnectionString(string connectionString)
        {
            // Hide password for security
            var parts = connectionString.Split(';');
            var masked = new System.Text.StringBuilder();
            
            foreach (var part in parts)
            {
                if (part.Trim().StartsWith("Password", StringComparison.OrdinalIgnoreCase))
                {
                    masked.Append("Password=***;");
                }
                else
                {
                    masked.Append(part).Append(';');
                }
            }

            return masked.ToString().TrimEnd(';');
        }
    }
}
