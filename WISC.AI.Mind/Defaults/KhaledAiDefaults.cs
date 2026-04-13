namespace WISC.AI.Mind
{
    /// <summary>
    /// Khaled's AI Defaults - Zero Configuration
    /// Hardcoded values for AI Mind module
    /// </summary>
    public static class KhaledAiDefaults
    {
        /// <summary>
        /// Default LLM Provider - Gemini 1.5 Pro
        /// </summary>
        public const string DefaultLlmProvider = "Gemini-1.5-Pro";

        /// <summary>
        /// Default Language - Arabic (Primary focus for WISC)
        /// </summary>
        public const string DefaultLanguage = "ar";  // Arabic

        /// <summary>
        /// Arabic fallback message for ambiguous prompts
        /// Professional and clear for end users
        /// </summary>
        public const string ArabicFallbackMessage = 
            "عذراً، لم أتمكن من فهم طلبك بشكل واضح. " +
            "يرجى إعادة صياغة السؤال بشكل أكثر تحديداً، " +
            "مثال: 'أرني كل المنتجات التي سعرها أكبر من 100'";

        /// <summary>
        /// English fallback message (secondary)
        /// </summary>
        public const string EnglishFallbackMessage = 
            "Sorry, I couldn't understand your request clearly. " +
            "Please rephrase your question more specifically, " +
            "for example: 'Show me all products with price greater than 100'";

        /// <summary>
        /// Default max tokens for response
        /// </summary>
        public const int DefaultMaxTokens = 2048;

        /// <summary>
        /// Default temperature for creativity vs precision
        /// Lower = more deterministic SQL
        /// </summary>
        public const float DefaultTemperature = 0.1f;

        /// <summary>
        /// Default timeout in seconds
        /// </summary>
        public const int DefaultTimeoutSeconds = 30;

        /// <summary>
        /// System prompt template for SQL generation
        /// </summary>
        public const string SqlSystemPrompt = @"You are an expert SQL generator for databases. 
Your task is to convert natural language questions into clean, valid SQL queries.

RULES:
1. Only output the SQL query, no explanations
2. Use the provided schema to understand table/column names
3. Always use valid SQL syntax for the specified database type
4. For Arabic prompts, understand the intent and generate equivalent SQL
5. If the request is ambiguous, output: ERROR: [reason in Arabic]

EXAMPLES:
Arabic: هات لي كل المنتجات → SQL: SELECT * FROM Products
Arabic: أرني الطلبات من الشهر الماضي → SQL: SELECT * FROM Orders WHERE CreatedAt >= DATEADD(month, -1, GETDATE())

SCHEMA: {schema}

USER QUESTION: {prompt}

SQL:";

        /// <summary>
        /// Get fallback message based on language
        /// </summary>
        public static string GetFallbackMessage(string language = "ar")
        {
            return language.ToLower() switch
            {
                "ar" => ArabicFallbackMessage,
                _ => EnglishFallbackMessage
            };
        }
    }
}
