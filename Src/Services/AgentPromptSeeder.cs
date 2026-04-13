using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// Agent Prompt Seeder - Loads PROMPT.md files into Database
    /// One-time setup: Migrates file-based prompts to DB
    /// </summary>
    public class AgentPromptSeeder
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly ILogger<AgentPromptSeeder> _logger;
        private readonly string _agentsDirectory;

        public AgentPromptSeeder(
            WiscMindDbContext dbContext,
            ILogger<AgentPromptSeeder> logger,
            string agentsDirectory = "Src/agents")
        {
            _dbContext = dbContext;
            _logger = logger;
            _agentsDirectory = agentsDirectory;
        }

        /// <summary>
        /// Seed all agent prompts from files to database
        /// </summary>
        public async Task SeedAllAsync()
        {
            _logger.LogInformation("Starting Agent Prompt Seeding...");

            var agents = new List<(string folder, string name, string specialization, int order)>
            {
                ("01_intent_classifier", "Intent Classifier", "NLP Analysis - Extract intents from Arabic speech", 1),
                ("02_entity_resolver", "Entity Resolver", "Database Lookup - Match contacts and products", 2),
                ("03_loan_advance", "Loan Advance Agent", "Financial Calculator - Build loan drafts with installments", 3),
                ("04_invoice_builder", "Invoice Builder", "Invoice Generator - Calculate taxes and line totals", 4),
                ("05_notification_alert", "Notification Alert", "Alert Scheduler - Create payment reminders", 5),
                ("06_validation_confirm", "Validation Confirm", "Data Validator - Final check before execution", 6)
            };

            foreach (var (folder, name, specialization, order) in agents)
            {
                await SeedAgentAsync(folder, name, specialization, order);
            }

            // Seed Master Router
            await SeedMasterRouterAsync();

            _logger.LogInformation("Agent Prompt Seeding completed.");
        }

        private async Task SeedAgentAsync(string folder, string displayName, string specialization, int order)
        {
            try
            {
                var filePath = Path.Combine(_agentsDirectory, folder, "PROMPT.md");
                
                if (!File.Exists(filePath))
                {
                    _logger.LogWarning("Prompt file not found: {Path}", filePath);
                    return;
                }

                var content = await File.ReadAllTextAsync(filePath);
                var agentName = folder; // e.g., "01_intent_classifier"

                // Check if already exists
                var existing = await _dbContext.AgentPrompts
                    .FirstOrDefaultAsync(a => a.AgentName == agentName);

                if (existing != null)
                {
                    // Update if content changed
                    if (existing.SystemPrompt != content)
                    {
                        existing.SystemPrompt = content;
                        existing.Version++;
                        existing.UpdatedAt = DateTime.UtcNow;
                        _logger.LogInformation("Updated agent: {AgentName} (v{Version})", agentName, existing.Version);
                    }
                    else
                    {
                        _logger.LogDebug("Agent unchanged: {AgentName}", agentName);
                    }
                }
                else
                {
                    // Create new
                    var prompt = new AgentPrompt
                    {
                        AgentName = agentName,
                        AgentDisplayName = displayName,
                        Specialization = specialization,
                        SystemPrompt = content,
                        Version = 1,
                        ExecutionOrder = order,
                        ModelConfig = "{ \"model\": \"gpt-4\", \"temperature\": 0.1, \"max_tokens\": 2000 }",
                        IsActive = true
                    };

                    _dbContext.AgentPrompts.Add(prompt);
                    _logger.LogInformation("Created agent: {AgentName}", agentName);
                }

                await _dbContext.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to seed agent: {Folder}", folder);
            }
        }

        private async Task SeedMasterRouterAsync()
        {
            try
            {
                var filePath = Path.Combine(_agentsDirectory, "MASTER_ROUTER_PROMPT.md");
                
                if (!File.Exists(filePath))
                {
                    _logger.LogWarning("Master Router prompt file not found");
                    return;
                }

                var content = await File.ReadAllTextAsync(filePath);

                var existing = await _dbContext.AgentPrompts
                    .FirstOrDefaultAsync(a => a.AgentName == "MASTER_ROUTER");

                if (existing != null)
                {
                    if (existing.SystemPrompt != content)
                    {
                        existing.SystemPrompt = content;
                        existing.Version++;
                        existing.UpdatedAt = DateTime.UtcNow;
                    }
                }
                else
                {
                    var prompt = new AgentPrompt
                    {
                        AgentName = "MASTER_ROUTER",
                        AgentDisplayName = "Master Router",
                        Specialization = "Orchestrator - Manages agent chain execution",
                        SystemPrompt = content,
                        Version = 1,
                        ExecutionOrder = 0, // First
                        ModelConfig = "{ \"model\": \"gpt-4\", \"temperature\": 0.0, \"max_tokens\": 1000 }",
                        IsActive = true
                    };

                    _dbContext.AgentPrompts.Add(prompt);
                }

                await _dbContext.SaveChangesAsync();
                _logger.LogInformation("Master Router seeded successfully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to seed Master Router");
            }
        }

        /// <summary>
        /// Get seeding status report
        /// </summary>
        public async Task<SeedingReport> GetStatusAsync()
        {
            var totalAgents = await _dbContext.AgentPrompts.CountAsync();
            var activeAgents = await _dbContext.AgentPrompts.CountAsync(a => a.IsActive);
            var totalVersions = await _dbContext.AgentPrompts.SumAsync(a => a.Version);

            return new SeedingReport
            {
                TotalAgents = totalAgents,
                ActiveAgents = activeAgents,
                TotalVersions = totalVersions,
                LastUpdated = await _dbContext.AgentPrompts
                    .MaxAsync(a => (DateTime?)a.UpdatedAt) ?? DateTime.MinValue
            };
        }
    }

    public class SeedingReport
    {
        public int TotalAgents { get; set; }
        public int ActiveAgents { get; set; }
        public int TotalVersions { get; set; }
        public DateTime LastUpdated { get; set; }
    }
}
