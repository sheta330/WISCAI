using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Infrastructure.Data;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// Agent Prompt Loader - Reads Prompts from Database (Not Files)
    /// </summary>
    public class AgentPromptLoader
    {
        private readonly WiscMindDbContext _dbContext;
        private readonly ILogger<AgentPromptLoader> _logger;

        public AgentPromptLoader(WiscMindDbContext dbContext, ILogger<AgentPromptLoader> logger)
        {
            _dbContext = dbContext;
            _logger = logger;
        }

        /// <summary>
        /// Get all active agents in execution order
        /// </summary>
        public async Task<List<AgentPrompt>> GetActiveAgentsAsync()
        {
            var agents = await _dbContext.AgentPrompts
                .Where(a => a.IsActive)
                .OrderBy(a => a.ExecutionOrder)
                .AsNoTracking()
                .ToListAsync();

            _logger.LogDebug("Loaded {Count} active agents from database", agents.Count);
            return agents;
        }

        /// <summary>
        /// Get specific agent by name
        /// </summary>
        public async Task<AgentPrompt?> GetAgentAsync(string agentName)
        {
            var agent = await _dbContext.AgentPrompts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.AgentName == agentName && a.IsActive);

            if (agent == null)
            {
                _logger.LogWarning("Agent not found or inactive: {AgentName}", agentName);
            }

            return agent;
        }

        /// <summary>
        /// Get Master Router prompt
        /// </summary>
        public async Task<AgentPrompt?> GetMasterRouterAsync()
        {
            return await GetAgentAsync("MASTER_ROUTER");
        }

        /// <summary>
        /// Get agent chain for a specific session
        /// Returns ordered list of agents to execute
        /// </summary>
        public async Task<List<AgentChainStep>> GetAgentChainAsync(List<string> requiredIntents)
        {
            var chain = new List<AgentChainStep>();

            // Always start with Master Router
            var masterRouter = await GetMasterRouterAsync();
            if (masterRouter != null)
            {
                chain.Add(new AgentChainStep
                {
                    Step = 0,
                    AgentName = masterRouter.AgentName,
                    AgentDisplayName = masterRouter.AgentDisplayName,
                    SystemPrompt = masterRouter.SystemPrompt,
                    ModelConfig = masterRouter.ModelConfig
                });
            }

            // Intent Classifier - always needed
            var intentClassifier = await GetAgentAsync("01_intent_classifier");
            if (intentClassifier != null)
            {
                chain.Add(new AgentChainStep
                {
                    Step = 1,
                    AgentName = intentClassifier.AgentName,
                    AgentDisplayName = intentClassifier.AgentDisplayName,
                    SystemPrompt = intentClassifier.SystemPrompt,
                    ModelConfig = intentClassifier.ModelConfig
                });
            }

            // Entity Resolver - always needed
            var entityResolver = await GetAgentAsync("02_entity_resolver");
            if (entityResolver != null)
            {
                chain.Add(new AgentChainStep
                {
                    Step = 2,
                    AgentName = entityResolver.AgentName,
                    AgentDisplayName = entityResolver.AgentDisplayName,
                    SystemPrompt = entityResolver.SystemPrompt,
                    ModelConfig = entityResolver.ModelConfig
                });
            }

            // Specialized agents based on intents
            int step = 3;

            if (requiredIntents.Any(i => i.Contains("LOAN")))
            {
                var loanAgent = await GetAgentAsync("03_loan_advance");
                if (loanAgent != null)
                {
                    chain.Add(new AgentChainStep
                    {
                        Step = step++,
                        AgentName = loanAgent.AgentName,
                        AgentDisplayName = loanAgent.AgentDisplayName,
                        SystemPrompt = loanAgent.SystemPrompt,
                        ModelConfig = loanAgent.ModelConfig
                    });
                }
            }

            if (requiredIntents.Any(i => i.Contains("PURCHASE") || i.Contains("SALE")))
            {
                var invoiceAgent = await GetAgentAsync("04_invoice_builder");
                if (invoiceAgent != null)
                {
                    chain.Add(new AgentChainStep
                    {
                        Step = step++,
                        AgentName = invoiceAgent.AgentName,
                        AgentDisplayName = invoiceAgent.AgentDisplayName,
                        SystemPrompt = invoiceAgent.SystemPrompt,
                        ModelConfig = invoiceAgent.ModelConfig
                    });
                }
            }

            // Notification Alert - always
            var notificationAgent = await GetAgentAsync("05_notification_alert");
            if (notificationAgent != null)
            {
                chain.Add(new AgentChainStep
                {
                    Step = step++,
                    AgentName = notificationAgent.AgentName,
                    AgentDisplayName = notificationAgent.AgentDisplayName,
                    SystemPrompt = notificationAgent.SystemPrompt,
                    ModelConfig = notificationAgent.ModelConfig
                });
            }

            // Validation Confirm - always last
            var validationAgent = await GetAgentAsync("06_validation_confirm");
            if (validationAgent != null)
            {
                chain.Add(new AgentChainStep
                {
                    Step = step++,
                    AgentName = validationAgent.AgentName,
                    AgentDisplayName = validationAgent.AgentDisplayName,
                    SystemPrompt = validationAgent.SystemPrompt,
                    ModelConfig = validationAgent.ModelConfig,
                    IsFinal = true
                });
            }

            _logger.LogInformation("Built agent chain with {Count} steps for intents: {Intents}",
                chain.Count, string.Join(", ", requiredIntents));

            return chain;
        }

        /// <summary>
        /// Toggle agent active/inactive status
        /// </summary>
        public async Task<bool> ToggleAgentStatusAsync(string agentName, bool isActive)
        {
            var agent = await _dbContext.AgentPrompts
                .FirstOrDefaultAsync(a => a.AgentName == agentName);

            if (agent == null)
            {
                _logger.LogWarning("Cannot toggle - Agent not found: {AgentName}", agentName);
                return false;
            }

            agent.IsActive = isActive;
            agent.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();
            
            _logger.LogInformation("Agent {AgentName} is now {Status}",
                agentName, isActive ? "ACTIVE" : "INACTIVE");

            return true;
        }

        /// <summary>
        /// Update agent prompt content (Admin only)
        /// </summary>
        public async Task<bool> UpdatePromptAsync(string agentName, string newPromptContent)
        {
            var agent = await _dbContext.AgentPrompts
                .FirstOrDefaultAsync(a => a.AgentName == agentName);

            if (agent == null)
            {
                _logger.LogWarning("Cannot update - Agent not found: {AgentName}", agentName);
                return false;
            }

            agent.SystemPrompt = newPromptContent;
            agent.Version++;
            agent.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();
            
            _logger.LogInformation("Updated agent {AgentName} to version {Version}",
                agentName, agent.Version);

            return true;
        }
    }

    /// <summary>
    /// Represents a step in the agent execution chain
    /// </summary>
    public class AgentChainStep
    {
        public int Step { get; set; }
        public string AgentName { get; set; } = "";
        public string AgentDisplayName { get; set; } = "";
        public string SystemPrompt { get; set; } = "";
        public string? ModelConfig { get; set; }
        public bool IsFinal { get; set; } = false;
    }
}
