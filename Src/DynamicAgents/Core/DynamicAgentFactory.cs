using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Wisc.Mind.DynamicAgents.Core
{
    /// <summary>
    /// مصنع الوكلاء الديناميكي - بيصنع وكلاء جديدة بناءً على الاحتياجات
    /// </summary>
    public class DynamicAgentFactory
    {
        private readonly ILogger<DynamicAgentFactory> _logger;
        private readonly Dictionary<string, AgentTemplate> _templates;

        public DynamicAgentFactory(ILogger<DynamicAgentFactory> logger)
        {
            _logger = logger;
            _templates = InitializeTemplates();
        }

        /// <summary>
        /// إنشاء وكيل جديد بناءً على الاحتياج
        /// </summary>
        public IAgent CreateAgent(AgentNeed need)
        {
            _logger.LogInformation("🏭 Creating new agent: {AgentType} based on user request", need.RequiredAgentType);

            Console.WriteLine($"\n🏭 DYNAMIC AGENT FACTORY: Creating '{need.RequiredAgentType}'");
            Console.WriteLine($"   📋 Description: {need.Description}");
            Console.WriteLine($"   🏷️  Keywords: {string.Join(", ", need.Keywords)}");
            Console.WriteLine($"   🔗 Dependencies: {string.Join(", ", need.Dependencies)}");

            // البحث عن قالب مناسب
            var template = GetTemplate(need.RequiredAgentType);
            
            // إنشاء الوكيل من القالب
            var agent = template.BuildAgent(need);

            _logger.LogInformation("✅ Created agent: {AgentId} - {DisplayName}", agent.AgentId, agent.DisplayName);
            Console.WriteLine($"   ✅ Agent created: {agent.DisplayName}\n");

            return agent;
        }

        /// <summary>
        /// إنشاء عدة وكلاء دفعة واحدة
        /// </summary>
        public List<IAgent> CreateAgents(List<AgentNeed> needs)
        {
            var created = new List<IAgent>();
            
            foreach (var need in needs)
            {
                try
                {
                    var agent = CreateAgent(need);
                    created.Add(agent);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to create agent: {AgentType}", need.RequiredAgentType);
                }
            }

            return created;
        }

        private Dictionary<string, AgentTemplate> InitializeTemplates()
        {
            return new Dictionary<string, AgentTemplate>
            {
                { "loan_processor", new LoanProcessorTemplate() },
                { "invoice_processor", new InvoiceProcessorTemplate() },
                { "report_generator", new ReportGeneratorTemplate() },
                { "notification_scheduler", new NotificationSchedulerTemplate() },
                { "currency_converter", new CurrencyConverterTemplate() },
                { "inventory_manager", new InventoryManagerTemplate() },
                { "generic", new GenericAgentTemplate() }
            };
        }

        private AgentTemplate GetTemplate(string agentType)
        {
            if (_templates.TryGetValue(agentType, out var template))
            {
                return template;
            }

            // استخدام القالب العام لو مالقيناش مطابق
            _logger.LogWarning("No specific template for {AgentType}, using generic", agentType);
            return _templates["generic"];
        }
    }

    /// <summary>
    /// قالب وكيل أساسي
    /// </summary>
    public abstract class AgentTemplate
    {
        public abstract IAgent BuildAgent(AgentNeed need);
    }

    /// <summary>
    /// قالب وكيل سلف
    /// </summary>
    public class LoanProcessorTemplate : AgentTemplate
    {
        public override IAgent BuildAgent(AgentNeed need)
        {
            return new RuntimeGeneratedAgent
            {
                AgentId = need.RequiredAgentType,
                DisplayName = $"💰 {need.RequiredAgentType}",
                Description = need.Description,
                Keywords = need.Keywords,
                Dependencies = need.Dependencies,
                Priority = need.Priority,
                CanHandleLogic = (request) =>
                {
                    var speech = request.UserSpeech?.ToLower() ?? "";
                    return need.Keywords.Any(k => speech.Contains(k.ToLower()));
                },
                ExecuteLogic = (request, context) =>
                {
                    var speech = request.UserSpeech?.ToLower() ?? "";
                    
                    // استخراج المبلغ
                    var amount = ExtractAmount(speech);
                    
                    // استخراج اسم الشخص
                    var contacts = context.GetData<List<string>>("contacts") ?? new List<string>();
                    var person = contacts.FirstOrDefault() ?? "غير محدد";

                    // حساب بسيط للفائدة
                    var interestRate = 0.10m; // 10%
                    var totalDue = amount * (1 + interestRate);

                    return Task.FromResult(new AgentResult
                    {
                        Success = true,
                        AgentId = need.RequiredAgentType,
                        Output = new Dictionary<string, object>
                        {
                            { "loan_type", "simple" },
                            { "principal", amount },
                            { "interest_rate", interestRate },
                            { "total_due", totalDue },
                            { "borrower", person },
                            { "created_dynamically", true },
                            { "reason", "Detected loan intent in user speech" }
                        },
                        Logs = new List<string> 
                        { 
                            $"Created DYNAMICALLY for loan processing",
                            $"Detected amount: {amount}",
                            $"Borrower: {person}"
                        }
                    });
                }
            };
        }

        private decimal ExtractAmount(string speech)
        {
            // استخراج أول رقم في النص
            var match = System.Text.RegularExpressions.Regex.Match(speech, @"(\d+)");
            return match.Success ? decimal.Parse(match.Value) : 0;
        }
    }

    /// <summary>
    /// قالب وكيل فاتورة
    /// </summary>
    public class InvoiceProcessorTemplate : AgentTemplate
    {
        public override IAgent BuildAgent(AgentNeed need)
        {
            return new RuntimeGeneratedAgent
            {
                AgentId = need.RequiredAgentType,
                DisplayName = $"📄 {need.RequiredAgentType}",
                Description = need.Description,
                Keywords = need.Keywords,
                Dependencies = need.Dependencies,
                Priority = need.Priority,
                CanHandleLogic = (request) =>
                {
                    var speech = request.UserSpeech?.ToLower() ?? "";
                    return need.Keywords.Any(k => speech.Contains(k.ToLower()));
                },
                ExecuteLogic = (request, context) =>
                {
                    var speech = request.UserSpeech?.ToLower() ?? "";
                    
                    var transactionType = speech.Contains("بعت") || speech.Contains("بيع") ? "SALE" : "PURCHASE";
                    var contacts = context.GetData<List<string>>("contacts") ?? new List<string>();

                    return Task.FromResult(new AgentResult
                    {
                        Success = true,
                        AgentId = need.RequiredAgentType,
                        Output = new Dictionary<string, object>
                        {
                            { "transaction_type", transactionType },
                            { "contact", contacts.FirstOrDefault() ?? "غير محدد" },
                            { "items_count", 0 },
                            { "total_amount", 0 },
                            { "created_dynamically", true },
                            { "reason", "Detected invoice intent in user speech" }
                        },
                        Logs = new List<string> { "DYNAMIC INVOICE AGENT created and executed" }
                    });
                }
            };
        }
    }

    /// <summary>
    /// قالب وكيل تقارير
    /// </summary>
    public class ReportGeneratorTemplate : AgentTemplate
    {
        public override IAgent BuildAgent(AgentNeed need)
        {
            return new RuntimeGeneratedAgent
            {
                AgentId = need.RequiredAgentType,
                DisplayName = $"📊 {need.RequiredAgentType}",
                Description = need.Description,
                Keywords = need.Keywords,
                Dependencies = need.Dependencies,
                Priority = need.Priority,
                CanHandleLogic = (request) => true,
                ExecuteLogic = (request, context) =>
                {
                    return Task.FromResult(new AgentResult
                    {
                        Success = true,
                        AgentId = need.RequiredAgentType,
                        Output = new Dictionary<string, object>
                        {
                            { "report_type", "dynamic" },
                            { "created_dynamically", true },
                            { "reason", "Detected report request" }
                        }
                    });
                }
            };
        }
    }

    /// <summary>
    /// قالب وكيل تنبيهات
    /// </summary>
    public class NotificationSchedulerTemplate : AgentTemplate
    {
        public override IAgent BuildAgent(AgentNeed need)
        {
            return new RuntimeGeneratedAgent
            {
                AgentId = need.RequiredAgentType,
                DisplayName = $"🔔 {need.RequiredAgentType}",
                Description = need.Description,
                Keywords = need.Keywords,
                Dependencies = need.Dependencies,
                Priority = need.Priority,
                CanHandleLogic = (request) => true,
                ExecuteLogic = (request, context) =>
                {
                    return Task.FromResult(new AgentResult
                    {
                        Success = true,
                        AgentId = need.RequiredAgentType,
                        Output = new Dictionary<string, object>
                        {
                            { "notification_type", "reminder" },
                            { "scheduled_date", DateTime.Now.AddDays(7) },
                            { "created_dynamically", true },
                            { "reason", "Detected notification request" }
                        }
                    });
                }
            };
        }
    }

    /// <summary>
    /// قالب وكيل عملات
    /// </summary>
    public class CurrencyConverterTemplate : AgentTemplate
    {
        public override IAgent BuildAgent(AgentNeed need)
        {
            return new RuntimeGeneratedAgent
            {
                AgentId = need.RequiredAgentType,
                DisplayName = $"💱 {need.RequiredAgentType}",
                Description = need.Description,
                Keywords = need.Keywords,
                Dependencies = need.Dependencies,
                Priority = need.Priority,
                CanHandleLogic = (request) => true,
                ExecuteLogic = (request, context) =>
                {
                    return Task.FromResult(new AgentResult
                    {
                        Success = true,
                        AgentId = need.RequiredAgentType,
                        Output = new Dictionary<string, object>
                        {
                            { "from_currency", "EGP" },
                            { "to_currency", "USD" },
                            { "exchange_rate", 0.032m },
                            { "created_dynamically", true },
                            { "reason", "Detected currency conversion request" }
                        }
                    });
                }
            };
        }
    }

    /// <summary>
    /// قالب وكيل مخزون
    /// </summary>
    public class InventoryManagerTemplate : AgentTemplate
    {
        public override IAgent BuildAgent(AgentNeed need)
        {
            return new RuntimeGeneratedAgent
            {
                AgentId = need.RequiredAgentType,
                DisplayName = $"📦 {need.RequiredAgentType}",
                Description = need.Description,
                Keywords = need.Keywords,
                Dependencies = need.Dependencies,
                Priority = need.Priority,
                CanHandleLogic = (request) => true,
                ExecuteLogic = (request, context) =>
                {
                    return Task.FromResult(new AgentResult
                    {
                        Success = true,
                        AgentId = need.RequiredAgentType,
                        Output = new Dictionary<string, object>
                        {
                            { "inventory_action", "query" },
                            { "warehouse", "main" },
                            { "created_dynamically", true },
                            { "reason", "Detected inventory request" }
                        }
                    });
                }
            };
        }
    }

    /// <summary>
    /// قالب عام لأي وكيل
    /// </summary>
    public class GenericAgentTemplate : AgentTemplate
    {
        public override IAgent BuildAgent(AgentNeed need)
        {
            return new RuntimeGeneratedAgent
            {
                AgentId = need.RequiredAgentType,
                DisplayName = $"🤖 {need.RequiredAgentType}",
                Description = need.Description,
                Keywords = need.Keywords,
                Dependencies = need.Dependencies,
                Priority = need.Priority,
                CanHandleLogic = (request) => true,
                ExecuteLogic = (request, context) =>
                {
                    return Task.FromResult(new AgentResult
                    {
                        Success = true,
                        AgentId = need.RequiredAgentType,
                        Output = new Dictionary<string, object>
                        {
                            { "created_dynamically", true },
                            { "reason", $"Generic agent for {need.RequiredAgentType}" }
                        }
                    });
                }
            };
        }
    }

    /// <summary>
    /// وكيل مولد في runtime
    /// </summary>
    public class RuntimeGeneratedAgent : IAgent
    {
        public string AgentId { get; set; }
        public string DisplayName { get; set; }
        public string Description { get; set; }
        public List<string> Keywords { get; set; } = new();
        public List<string> Dependencies { get; set; } = new();
        public int Priority { get; set; }

        public Func<AgentRequest, bool> CanHandleLogic { get; set; }
        public Func<AgentRequest, AgentContext, Task<AgentResult>> ExecuteLogic { get; set; }

        public Task<bool> CanHandleAsync(AgentRequest request)
        {
            return Task.FromResult(CanHandleLogic?.Invoke(request) ?? true);
        }

        public Task<AgentResult> ExecuteAsync(AgentRequest request, AgentContext context)
        {
            return ExecuteLogic?.Invoke(request, context) ?? Task.FromResult(new AgentResult
            {
                Success = false,
                AgentId = AgentId,
                ErrorMessage = "Execute logic not defined"
            });
        }
    }
}
