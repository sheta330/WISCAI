using System.Threading.Tasks;

namespace Wisc.Mind.DynamicAgents.Rag.Interfaces
{
    public class CommandResult
    {
        public string Sql { get; set; } = string.Empty;
        public string Explanation { get; set; } = string.Empty;
        public List<string> Parameters { get; set; } = new();
        public bool IsComplexQuery { get; set; }
    }

    public interface ICommandGenerator
    {
        Task<CommandResult> GenerateAsync(string contextPrompt, 
                                            string userSpeech, 
                                            string dbType);

        /// <summary>
        /// Refine a failed SQL query based on the error message
        /// </summary>
        Task<CommandResult> RefineQueryAsync(string contextPrompt,
                                               string userSpeech,
                                               string dbType,
                                               string failedSql,
                                               string errorMessage);
    }
}
