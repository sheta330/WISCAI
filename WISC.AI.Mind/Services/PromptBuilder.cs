using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WISC.AI.Mind
{
    /// <summary>
    /// Prompt Builder - Create optimized prompts with Arabic support
    /// </summary>
    public class PromptBuilder : IPromptBuilder
    {
        /// <summary>
        /// Build system prompt with schema context
        /// </summary>
        public string BuildSystemPrompt(string formattedSchema, string language = "ar")
        {
            var sb = new System.Text.StringBuilder();

            if (language == "ar")
            {
                // Arabic system prompt
                sb.AppendLine("أنت مولد SQL خبير. مهمتك هي تحويل الأسئلة باللغة الطبيعية إلى استعلامات SQL صحيحة.");
                sb.AppendLine();
                sb.AppendLine("القواعد:");
                sb.AppendLine("1. اخرج فقط استعلام SQL، بدون شرح");
                sb.AppendLine("2. استخدم المخطط المقدم لفهم أسماء الجداول والأعمدة");
                sb.AppendLine("3. استخدم صيغة SQL صحيحة لنوع قاعدة البيانات المحدد");
                sb.AppendLine("4. للاستعلامات العربية، افهم المقصود وولّد SQL المكافئ");
                sb.AppendLine("5. إذا كان الطلب غير واضح، اخرج: ERROR: [السبب]");
                sb.AppendLine();
                sb.AppendLine("أمثلة:");
                sb.AppendLine("العربية: هات لي كل المنتجات → SQL: SELECT * FROM Products");
                sb.AppendLine("العربية: أرني الطلبات من الشهر الماضي → SQL: SELECT * FROM Orders WHERE CreatedAt >= DATEADD(month, -1, GETDATE())");
            }
            else
            {
                // English system prompt (from Khaled's defaults)
                sb.AppendLine(KhaledAiDefaults.SqlSystemPrompt);
            }

            sb.AppendLine();
            sb.AppendLine("SCHEMA:");
            sb.AppendLine(formattedSchema);
            sb.AppendLine();
            sb.AppendLine("SQL:");

            return sb.ToString();
        }

        /// <summary>
        /// Enhance user prompt with context
        /// </summary>
        public string EnhancePrompt(string userPrompt, PromptContext context)
        {
            var enhanced = userPrompt;

            // Add database type hint if available
            if (!string.IsNullOrEmpty(context.DatabaseType.ToString()))
            {
                // Already handled in system prompt
            }

            // Handle Arabic processing
            if (context.UseArabicProcessing && context.Language == "ar")
            {
                enhanced = TranslateArabicTerms(enhanced);
            }

            return enhanced;
        }

        /// <summary>
        /// Detect language of user prompt
        /// </summary>
        public string DetectLanguage(string userPrompt)
        {
            if (string.IsNullOrWhiteSpace(userPrompt))
                return "en";

            // Check for Arabic characters (Unicode range: \u0600-\u06FF)
            var hasArabic = Regex.IsMatch(userPrompt, @"[\u0600-\u06FF]");
            if (hasArabic)
                return "ar";

            // Default to English
            return "en";
        }

        /// <summary>
        /// Translate Arabic technical terms to SQL concepts
        /// </summary>
        public string TranslateArabicTerms(string arabicPrompt)
        {
            var translations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // Operations
                { "هات", "show" },
                { "أرني", "show" },
                { "اعرض", "show" },
                { "أعطني", "give" },
                { "احذف", "delete" },
                { "عدّل", "update" },
                { "أضف", "add" },
                { "جديد", "new" },

                // Aggregations
                { "عد", "count" },
                { "مجموع", "sum" },
                { "متوسط", "average" },
                { "أقصى", "max" },
                { "أدنى", "min" },

                // Comparisons
                { "أكبر من", ">" },
                { "أعلى من", ">" },
                { "أقل من", "<" },
                { "أصغر من", "<" },
                { "يساوي", "=" },
                { "يفوق", ">" },
                { "يقل", "<" },

                // Logic
                { "و", "AND" },
                { "أو", "OR" },
                { "ليس", "NOT" },
                { "كل", "all" },

                // Time
                { "اليوم", "today" },
                { "الأمس", "yesterday" },
                { "الأسبوع", "week" },
                { "الشهر", "month" },
                { "السنة", "year" },
                { "الآن", "now" },

                // Sorting
                { "رتب", "order" },
                { "تصاعدي", "asc" },
                { "تنازلي", "desc" },

                // Existence
                { "يوجد", "exists" },
                { "فارغ", "null" },
                { "ممتلئ", "not null" },
            };

            var lowerPrompt = arabicPrompt.ToLowerInvariant();
            var translated = arabicPrompt;

            // Replace Arabic terms with SQL equivalents
            foreach (var translation in translations)
            {
                translated = Regex.Replace(
                    translated,
                    $"\\b{translation.Key}\\b",
                    translation.Value,
                    RegexOptions.IgnoreCase);
            }

            return translated;
        }

        /// <summary>
        /// Extract mentioned entities (tables, columns) from prompt
        /// </summary>
        public IReadOnlyList<string> ExtractEntities(string userPrompt, string rawSchemaJson)
        {
            var entities = new List<string>();
            var lowerPrompt = userPrompt.ToLowerInvariant();

            // Common Arabic entity words to look for
            var entityPatterns = new[]
            {
                // Products/Merchandise
                "منتج", "منتجات", "بضاعة", "سلع",
                
                // Orders/Transactions
                "طلب", "طلبات", "فاتورة", "فواتير", "معاملة", "معاملات",
                
                // Customers
                "عميل", "عملاء", "زبون", "زبائن", "مشترك",
                
                // Categories
                "فئة", "فئات", "تصنيف", "تصنيفات", "نوع", "أنواع",
                
                // Inventory
                "مخزون", "كمية", "رصيد", "متوفر", "باقي",
                
                // Pricing
                "سعر", "أسعار", "تكلفة", "ثمن", "قيمة",
                
                // IDs/Names
                "رقم", "كود", "اسم", "وصف", "تفاصيل"
            };

            foreach (var pattern in entityPatterns)
            {
                if (lowerPrompt.Contains(pattern.ToLowerInvariant()))
                {
                    entities.Add(pattern);
                }
            }

            return entities.Distinct().ToList();
        }
    }
}
