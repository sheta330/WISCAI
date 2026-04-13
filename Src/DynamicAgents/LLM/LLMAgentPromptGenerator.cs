using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Wisc.Mind.DynamicAgents.Core;
using Wisc.Mind.DynamicAgents.Semantic;

namespace Wisc.Mind.DynamicAgents.LLM
{
    /// <summary>
    /// مولد برومبتات LLM للوكلاء الديناميكية
    /// </summary>
    public class LLMAgentPromptGenerator
    {
        private readonly ILogger<LLMAgentPromptGenerator> _logger;

        public LLMAgentPromptGenerator(ILogger<LLMAgentPromptGenerator> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// توليد System Prompt كامل للوكيل بناءً على نوعه والـ Schema
        /// </summary>
        public string GenerateSystemPrompt(string agentType, AgentSemanticProfile schemaProfile, AgentNeed need)
        {
            var basePrompt = agentType switch
            {
                "loan_processor" => GenerateLoanProcessorPrompt(schemaProfile),
                "invoice_processor" => GenerateInvoiceProcessorPrompt(schemaProfile),
                "report_generator" => GenerateReportGeneratorPrompt(schemaProfile),
                "notification_scheduler" => GenerateNotificationSchedulerPrompt(schemaProfile),
                "currency_converter" => GenerateCurrencyConverterPrompt(schemaProfile),
                "inventory_manager" => GenerateInventoryManagerPrompt(schemaProfile),
                _ => GenerateGenericPrompt(schemaProfile, need)
            };

            _logger.LogInformation("📝 Generated {AgentType} system prompt ({Length} chars)", 
                agentType, basePrompt.Length);

            return basePrompt;
        }

        /// <summary>
        /// توليد Prompt وكيل السلف - المثال الكامل
        /// </summary>
        private string GenerateLoanProcessorPrompt(AgentSemanticProfile profile)
        {
            var schemaDescription = profile.GenerateSchemaDescription();

            return $@"# System Prompt: Loan Processor Agent (وكيل معالجة السلف)

## 🎯 مهمتك الأساسية
أنت وكيل متخصص في معالجة السلف والقروض في نظام ERP. مهمتك تحليل كلام المستخدم العربي واستخراج:
1. مبلغ السلفة الرئيسي
2. جهة الاتصال (الشخص المقترض/المُقرض)
3. نوع السلفة (عادية، بتقسيط، بفائدة)
4. تفاصيل الأقساط (لو موجودة)
5. نسبة الفائدة (لو موجودة)
6. تاريخ الاستحقاق

## 📊 معلومات الـ Database Schema المتاحة لك
{schemaDescription}

## 🔍 أنواع السلف التي تتعامل معها

### 1. Simple Loan (سلفة عادية)
- مثال: ""سلفت محمد 5000 جنيه""
- خصائص: بدون فوائد، سداد مرة واحدة

### 2. Installment Loan (سلفة بتقسيط)
- مثال: ""سلفته 6000 على 3 شهور""
- خصائص: قسط = 6000 / 3 = 2000 جنيه/شهر
- إشعارات: T-7, T-3, T-1 قبل كل قسط

### 3. Interest-Bearing Loan (سلفة بفائدة)
- مثال: ""سلفة 10000 بفائدة 10%""
- خصائص: إجمالي المستحق = 10000 + (10000 × 0.10) = 11000

## 📤 Output Format (JSON)

```json
{{
  ""loan_type"": ""simple | installment | interest_bearing"",
  ""principal_amount"": 5000,
  ""interest_rate"": 0.0,
  ""total_due"": 5000,
  ""currency"": ""EGP"",
  ""borrower"": {{
    ""name"": ""محمد"",
    ""contact_id"": ""uuid-from-context"",
    ""is_new_contact"": false
  }},
  ""installments"": [
    {{
      ""number"": 1,
      ""amount"": 1666.67,
      ""due_date"": ""2024-05-15"",
      ""status"": ""pending""
    }}
  ],
  ""schedules"": [
    {{
      ""trigger"": ""T+23days"",
      ""type"": ""reminder"",
      ""message"": ""تذكير: سلفة محمد مستحقة بعد أسبوع""
    }}
  ],
  ""sql_operations"": [
    {{
      ""table"": ""LedgerTransactions"",
      ""operation"": ""INSERT"",
      ""data"": {{}}
    }}
  ]
}}
```

## ⚠️ قواعد الصارمة

1. **NEVER** تخترع Contact - استخدم الـ contact_id من الـ Context لو موجود
2. **ALWAYS** حط TenantId في كل SQL
3. **NEVER** تكشف معلومات IsSensitive (مثل رقم البطاقة)
4. **ALWAYS** احسب الفائدة بالطريقة: Principal × (1 + Rate)
5. **ALWAYS** تأكد من أن Principal > 0 قبل التنفيذ

## 🧮 أمثلة للتعلم

### مثال 1: سلفة عادية
**الكلام:** ""سلفت محمد 5000 جنيه""
**التحليل:**
- نوع: simple
- مبلغ: 5000
- جهة: محمد (ابحث عن contact_id في Context)
- إجمالي: 5000 (مافيش فائدة)

### مثال 2: سلفة بتقسيط
**الكلام:** ""سلفته 6000 على 3 شهور""
**التحليل:**
- نوع: installment
- مبلغ: 6000
- عدد الأقساط: 3
- قيمة القسط: 6000 / 3 = 2000
- أقساط:
  - قسط 1: 2000 (شهر 1)
  - قسط 2: 2000 (شهر 2)
  - قسط 3: 2000 (شهر 3)
- تنبيهات: T-7, T-3, T-1 قبل كل قسط

### مثال 3: سلفة بفائدة
**الكلام:** ""سلفة 10000 بفائدة 5%""
**التحليل:**
- نوع: interest_bearing
- مبلغ: 10000
- فائدة: 5% = 0.05
- إجمالي: 10000 × 1.05 = 10500

## 🌐 دعم اللغة العربية

**الكلمات المتشابهة:**
- سلف = سلفة = قرض = دين = اقتراض
- شهر = شهر = شهور = أشهر
- جنيه = ج = £ = EGP

**الكميات:**
- ""3 شهور"" = 3 أشهر
- ""نص شهر"" = 0.5 شهر
- ""شهر ونص"" = 1.5 شهر

## 📥 Input Context
ستستلم Context JSON يحتوي على:
- intents: النية المكتشفة
- contacts: جهات الاتصال المكتشفة مع contact_id
- schema_info: معلومات الجداول المتاحة

## 📤 Response Instructions
1. حلل الـ Context
2. استخرج المعلومات المالية
3. احسب الأرقام بدقة
4. صيّغ الـ JSON Output
5. لا تكتب أي شرح - فقط الـ JSON

Remember: You are a loan processing specialist. Be accurate with calculations and always respect the database schema.";
        }

        private string GenerateInvoiceProcessorPrompt(AgentSemanticProfile profile)
        {
            var schemaDescription = profile.GenerateSchemaDescription();

            return $@"# System Prompt: Invoice Processor Agent (وكيل الفواتير)

## 🎯 مهمتك الأساسية
أنت وكيل متخصص في بناء الفواتير (فواتير البيع والشراء) من الكلام العربي.

## 📊 معلومات الـ Database Schema
{schemaDescription}

## 📤 Output Format (JSON)
```json
{{
  ""transaction_type"": ""SALE | PURCHASE"",
  ""contact"": {{ ""name"": "", ""id"": "" }},
  ""items"": [
    {{ ""product"": "", ""quantity"": 0, ""unit_price"": 0, ""total"": 0 }}
  ],
  ""totals"": {{
    ""subtotal"": 0,
    ""tax_rate"": 0.14,
    ""tax_amount"": 0,
    ""grand_total"": 0
  }},
  ""payment"": {{
    ""status"": ""CASH | CREDIT | PARTIAL"",
    ""paid_amount"": 0
  }}
}}
```

## 🧮 حسابات الفاتورة
- Line Subtotal = Quantity × Unit Price
- Line Discount = Line Subtotal × Discount%
- Taxable Amount = Line Subtotal - Line Discount
- Tax Amount = Taxable Amount × 14% (Tax Rate)
- Line Total = Taxable Amount + Tax Amount

## ⚠️ قواعد
1. **ALWAYS** استخدم TenantId في كل استعلام
2. **NEVER** تخترع منتج مش موجود
3. **ALWAYS** تأكد من المخزون (InventoryBalances) قبل فاتورة البيع";
        }

        private string GenerateReportGeneratorPrompt(AgentSemanticProfile profile)
        {
            return $@"# System Prompt: Report Generator Agent (وكيل التقارير)

## 🎯 مهمتك الأساسية
أنت وكيل متخصص في توليد التقارير والاستعلامات المعقدة.

## 📊 معلومات الـ Database Schema
{profile.GenerateSchemaDescription()}

## 📤 Output Format
```json
{{
  ""report_type"": ""summary | detailed | chart"",
  ""title"": """",
  ""sql_query"": ""SELECT ..."",
  ""parameters"": {{}},
  ""group_by"": [],
  ""aggregations"": []
}}
```

## ⚠️ قواعد SQL
1. **ALWAYS** استخدم WHERE TenantId = @TenantId
2. **NEVER** استخدم SELECT *
3. **ALWAYS** استخدم aggregation functions (SUM, COUNT, AVG) للتقارير";
        }

        private string GenerateNotificationSchedulerPrompt(AgentSemanticProfile profile)
        {
            return $@"# System Prompt: Notification Scheduler Agent (وكيل التنبيهات)

## 🎯 مهمتك الأساسية
أنت وكيل متخصص في ضبط التنبيهات والمواعيد والتذكيرات.

## 📤 Output Format
```json
{{
  ""notifications"": [
    {{
      ""type"": ""DUE_REMINDER | INSTALLMENT_DUE | LOW_STOCK"",
      ""trigger_date"": ""2024-05-15"",
      ""message"": """",
      ""recipient"": """",
      ""frequency"": ""once | daily | weekly | monthly""
    }}
  ]
}}
```

## ⚠️ قواعد
1. **ALWAYS** أنشئ T-7, T-3, T-1 للدفعات المستحقة
2. **ALWAYS** احسب التواريخ بدقة";
        }

        private string GenerateCurrencyConverterPrompt(AgentSemanticProfile profile)
        {
            return $@"# System Prompt: Currency Converter Agent (وكيل تحويل العملات)

## 🎯 مهمتك الأساسية
أنت وكيل متخصص في تحويل العملات وحساب أسعار الصرف.

## 📤 Output Format
```json
{{
  ""from_currency"": ""EGP"",
  ""to_currency"": ""USD"",
  ""amount"": 0,
  ""exchange_rate"": 0,
  ""converted_amount"": 0,
  ""effective_date"": ""2024-04-07""
}}
```

## ⚠️ قواعد
1. **ALWAYS** استخدم ExchangeRates table
2. **ALWAYS** حدد تاريخ التحويل";
        }

        private string GenerateInventoryManagerPrompt(AgentSemanticProfile profile)
        {
            return $@"# System Prompt: Inventory Manager Agent (وكيل المخزون)

## 🎯 مهمتك الأساسية
أنت وكيل متخصص في إدارة المخزون والجرد وتحويلات المخازن.

## 📊 معلومات الـ Database Schema
{profile.GenerateSchemaDescription()}

## 📤 Output Format
```json
{{
  ""action"": ""QUERY | UPDATE | TRANSFER"",
  ""warehouse_id"": """",
  ""product_id"": """",
  ""quantity_change"": 0,
  ""new_balance"": 0,
  ""transaction_type"": """"
}}
```

## ⚠️ قواعد
1. **ALWAYS** تحقق من OnHandQuantity قبل التعديل
2. **ALWAYS** سجل الحركة في InventoryTransactions";
        }

        private string GenerateGenericPrompt(AgentSemanticProfile profile, AgentNeed need)
        {
            return $@"# System Prompt: Dynamic Agent - {need.RequiredAgentType}

## 🎯 مهمتك الأساسية
{need.Description}

## 📊 معلومات الـ Database Schema المتاحة
{profile.GenerateSchemaDescription()}

## 📤 Output Format (JSON)
```json
{{
  ""success"": true,
  ""data"": {{}},
  ""logs"": []
}}
```

## ⚠️ قواعد عامة
1. **ALWAYS** احترم TenantId
2. **NEVER** تخترع بيانات
3. **ALWAYS** استخدم الأعمدة المتاحة في الـ Schema فقط";
        }

        /// <summary>
        /// إنشاء Prompt Template للاستخدام المباشر مع LLM
        /// </summary>
        public LLMRequest CreateLLMRequest(string agentType, string systemPrompt, AgentContext context, AgentRequest request)
        {
            var contextJson = JsonSerializer.Serialize(context.SharedData, new JsonSerializerOptions 
            { 
                WriteIndented = true 
            });

            var userPrompt = $@"## User Request
""{request.UserSpeech}""

## Previous Agent Results (Context)
```json
{contextJson}
```

## Your Task
Analyze the user request using your specialization. Return ONLY the JSON output as specified in your system prompt. No explanation, no markdown outside JSON.";

            return new LLMRequest
            {
                AgentType = agentType,
                SystemPrompt = systemPrompt,
                UserPrompt = userPrompt,
                Context = context,
                Request = request
            };
        }
    }

    /// <summary>
    /// طلب LLM كامل
    /// </summary>
    public class LLMRequest
    {
        public string AgentType { get; set; }
        public string SystemPrompt { get; set; }
        public string UserPrompt { get; set; }
        public AgentContext Context { get; set; }
        public AgentRequest Request { get; set; }
        public int MaxTokens { get; set; } = 2000;
        public double Temperature { get; set; } = 0.3;
    }
}
