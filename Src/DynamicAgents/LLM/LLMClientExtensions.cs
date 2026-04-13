using System.Threading.Tasks;

namespace Wisc.Mind.DynamicAgents.LLM
{
    /// <summary>
    /// امتدادات لـ ILLMClient
    /// </summary>
    public static class LLMClientExtensions
    {
        /// <summary>
        /// توليد رد من LLM باستخدام prompt مباشر
        /// </summary>
        public static async Task<string> GenerateResponseAsync(
            this ILLMClient client,
            string prompt,
            string model = "gemini-flash",
            double temperature = 0.3,
            int maxTokens = 2000)
        {
            var request = new LLMChatRequest
            {
                SystemPrompt = "You are a helpful AI assistant. Respond concisely and accurately.",
                UserPrompt = prompt,
                Model = model,
                Temperature = temperature,
                MaxTokens = maxTokens
            };

            var response = await client.SendAsync(request);
            return response?.Content ?? string.Empty;
        }

        /// <summary>
        /// توليد رد مع System Prompt مخصص
        /// </summary>
        public static async Task<string> GenerateResponseWithSystemPromptAsync(
            this ILLMClient client,
            string systemPrompt,
            string userPrompt,
            string model = "gemini-flash",
            double temperature = 0.3,
            int maxTokens = 2000)
        {
            var request = new LLMChatRequest
            {
                SystemPrompt = systemPrompt,
                UserPrompt = userPrompt,
                Model = model,
                Temperature = temperature,
                MaxTokens = maxTokens
            };

            var response = await client.SendAsync(request);
            return response?.Content ?? string.Empty;
        }
    }
}
