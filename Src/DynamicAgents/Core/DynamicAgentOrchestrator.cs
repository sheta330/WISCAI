
namespace Wisc.Mind.DynamicAgents.Core
{
    /// <summary>
    /// المُدير الديناميكي - الوكيل الرئيسي اللي بيشوف الطلب ويوزع على الوكلاء ويحدد مين يشتغل مع مين
    /// </summary>
    public class DynamicAgentOrchestrator
    {
        private readonly AgentRegistry _registry;
        private readonly AgentDependencyResolver _dependencyResolver;
        private readonly DynamicAgentFactory _agentFactory;
        private readonly ILogger<DynamicAgentOrchestrator> _logger;
        private readonly OrchestratorConfiguration _config;

        public DynamicAgentOrchestrator(
            AgentRegistry registry,
            AgentDependencyResolver dependencyResolver,
            DynamicAgentFactory agentFactory,
            ILogger<DynamicAgentOrchestrator> logger,
            OrchestratorConfiguration config = null)
        {
            _registry = registry;
            _dependencyResolver = dependencyResolver;
            _agentFactory = agentFactory;
            _logger = logger;
            _config = config ?? new OrchestratorConfiguration();
        }

        /// <summary>
        /// التحليل الذكي - المدير بيشوف الطلب ويقرر مين الوكلاء اللي محتاجينها</summary>
        public async Task<OrchestrationPlan> AnalyzeRequestAsync(AgentRequest request)
        {
            #region Console Header Title 
            _logger.LogInformation("🔍 Manager analyzing request: {Speech}", request.UserSpeech);
            
            Console.WriteLine("\n╔══════════════════════════════════════════════════════════╗");
            Console.WriteLine("║        🤖 MANAGER: Analyzing Request                     ║");
            Console.WriteLine("╠══════════════════════════════════════════════════════════╣");
            Console.WriteLine($"║  Input: \"{request.UserSpeech}\"");
            Console.WriteLine("╚══════════════════════════════════════════════════════════╝");
            #endregion

            // [REMOVED] Static keyword-based AgentNeedsAnalyzer - replaced by RAG Engine
            // The RagOrchestrator now handles dynamic intent classification and agent selection

            // 1. تقييم كل الوكلاء من الـ Registry
            var evaluations = await _registry.EvaluateAllAgentsAsync(request);
            
            // 2. اختيار الوكلاء اللي confidence عالي
            var selectedAgents = evaluations
                .Where(e => e.ConfidenceScore >= _config.MinimumConfidence)
                .Take(_config.MaxAgentsPerRequest)
                .ToList();

            if (!selectedAgents.Any())
            {
                _logger.LogWarning("No agents found for request: {Speech}", request.UserSpeech);
                return new OrchestrationPlan
                {
                    Success = false,
                    ErrorMessage = "لم يتم العثور على وكلاء مناسبين لهذا الطلب"
                };
            }

            // 3. عرض الوكلاء المختارة
            Console.WriteLine("\n📋 Selected Agents:");
            foreach (var eval in selectedAgents)
            {
                var deps = eval.RequiredDependencies.Any() 
                    ? $"[needs: {string.Join(", ", eval.RequiredDependencies)}]" 
                    : "[no deps]";
                Console.WriteLine($"   • {eval.DisplayName} ({eval.ConfidenceScore:P}) {deps}");
            }

            // 4. حل الاعتماديات وترتيب التنفيذ
            var executionPlan = _dependencyResolver.ResolveExecutionOrder(selectedAgents, _registry);
            _dependencyResolver.PrintExecutionPlan(executionPlan);

            return new OrchestrationPlan
            {
                Success = true,
                Request = request,
                SelectedAgents = selectedAgents,
                ExecutionPlan = executionPlan,
                EstimatedSteps = executionPlan.Count
            };
        }

        /// <summary>
        /// التنفيذ - شغل الوكلاء حسب الخطة</summary>
        public async Task<OrchestrationResult> ExecuteAsync(OrchestrationPlan plan)
        {
            if (!plan.Success)
            {
                return new OrchestrationResult
                {
                    Success = false,
                    ErrorMessage = plan.ErrorMessage
                };
            }

            var context = new AgentContext
            {
                SessionId = plan.Request.SessionId,
                OriginalSpeech = plan.Request.UserSpeech,
                AgentResults = new Dictionary<string, AgentResult>(),
                SharedData = new Dictionary<string, object>()
            };

            var results = new List<AgentResult>();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            Console.WriteLine("\n╔══════════════════════════════════════════════════════════╗");
            Console.WriteLine("║        🚀 EXECUTING AGENT CHAIN                          ║");
            Console.WriteLine("╚══════════════════════════════════════════════════════════╝\n");

            foreach (var step in plan.ExecutionPlan)
            {
                var agent = _registry.GetAgent(step.AgentId);
                if (agent == null)
                {
                    _logger.LogWarning("Agent {AgentId} not found in registry", step.AgentId);
                    continue;
                }

                // تحقق من الاعتماديات
                var missingDeps = step.Dependencies.Where(d => !context.HasAgentExecuted(d)).ToList();
                if (missingDeps.Any())
                {
                    _logger.LogError("Agent {AgentId} missing dependencies: {Deps}", 
                        step.AgentId, string.Join(", ", missingDeps));
                    continue;
                }

                Console.WriteLine($"▶️  Step {step.ExecutionOrder}: {agent.DisplayName}");
                
                try
                {
                    var result = await agent.ExecuteAsync(plan.Request, context);
                    results.Add(result);
                    context.AgentResults[step.AgentId] = result;
                    context.ExecutionLog.Add($"{step.AgentId}: {(result.Success ? "✅" : "❌")}");

                    if (result.Success)
                    {
                        Console.WriteLine($"   ✅ {agent.DisplayName} completed");
                        if (result.Output.Any())
                        {
                            foreach (var output in result.Output.Take(3))
                            {
                                Console.WriteLine($"      • {output.Key}: {output.Value}");
                            }
                        }
                    }
                    else
                    {
                        Console.WriteLine($"   ❌ {agent.DisplayName} failed: {result.ErrorMessage}");
                        if (_config.StopOnFailure)
                        {
                            break;
                        }
                    }

                    // لو الوكيل اقترح وكلاء تانيين نضيفهم
                    if (result.NextAgentRecommendations?.Any() == true)
                    {
                        Console.WriteLine($"   💡 Suggests: {string.Join(", ", result.NextAgentRecommendations)}");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error executing agent {AgentId}", step.AgentId);
                    Console.WriteLine($"   💥 {agent.DisplayName} crashed: {ex.Message}");
                    
                    if (_config.StopOnFailure)
                    {
                        break;
                    }
                }

                Console.WriteLine();
            }

            stopwatch.Stop();

            return new OrchestrationResult
            {
                Success = results.All(r => r.Success),
                SessionId = plan.Request.SessionId,
                Results = results,
                Context = context,
                ExecutionTimeMs = stopwatch.ElapsedMilliseconds,
                AgentsExecuted = results.Count
            };
        }

        /// <summary>
        /// شغل كل حاجة - من التحليل للتنفيذ</summary>
        public async Task<OrchestrationResult> RunAsync(AgentRequest request)
        {
            var plan = await AnalyzeRequestAsync(request);
            if (!plan.Success)
            {
                return new OrchestrationResult
                {
                    Success = false,
                    ErrorMessage = plan.ErrorMessage
                };
            }

            return await ExecuteAsync(plan);
        }
    }

    /// <summary>
    /// خطة التنسيق</summary>
    public class OrchestrationPlan
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public AgentRequest Request { get; set; }
        public List<AgentEvaluation> SelectedAgents { get; set; } = new();
        public List<AgentExecutionPlan> ExecutionPlan { get; set; } = new();
        public int EstimatedSteps { get; set; }
    }

    /// <summary>
    /// نتيجة التنسيق</summary>
    public class OrchestrationResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public Guid SessionId { get; set; }
        public List<AgentResult> Results { get; set; } = new();
        public AgentContext Context { get; set; }
        public long ExecutionTimeMs { get; set; }
        public int AgentsExecuted { get; set; }

        public void PrintSummary()
        {
            Console.WriteLine("\n╔══════════════════════════════════════════════════════════╗");
            Console.WriteLine("║           📊 EXECUTION SUMMARY                           ║");
            Console.WriteLine("╠══════════════════════════════════════════════════════════╣");
            Console.WriteLine($"║  Session: {SessionId}");
            Console.WriteLine($"║  Success: {(Success ? "✅ YES" : "❌ NO")}");
            Console.WriteLine($"║  Agents: {AgentsExecuted}");
            Console.WriteLine($"║  Time: {ExecutionTimeMs}ms");
            Console.WriteLine("╠══════════════════════════════════════════════════════════╣");
            Console.WriteLine("║  Results:");
            foreach (var result in Results)
            {
                var icon = result.Success ? "✅" : "❌";
                Console.WriteLine($"║    {icon} {result.AgentId}");
            }
            Console.WriteLine("╚══════════════════════════════════════════════════════════╝");

            if (Context?.SharedData?.Any() == true)
            {
                Console.WriteLine("\n📦 Shared Data:");
                foreach (var item in Context.SharedData)
                {
                    Console.WriteLine($"   • {item.Key}: {item.Value}");
                }
            }
        }
    }

    /// <summary>
    /// إعدادات المُدير</summary>
    public class OrchestratorConfiguration
    {
        public double MinimumConfidence { get; set; } = 0.3;
        public int MaxAgentsPerRequest { get; set; } = 10;
        public bool StopOnFailure { get; set; } = false;
        public bool EnableDynamicAgentCreation { get; set; } = true;
    }
}
