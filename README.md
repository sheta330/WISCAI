# WISC AI - نظام الوكلاء المتعددين

## 📁 هيكل المجلدات المنظم

```
d:\WISC\AI\
│
├── 📁 Config/                    ← ملفات الإعدادات والـ Postman
│   ├── AGENT_ASSISTANT_API_POSTMAN.json
│   ├── WISC_SmartQuery_Postman.json
│   └── SPEECH_TEST_SUITE.json
│
├── 📁 Docs/                      ← كل ملفات التوثيق (.md)
│   ├── AGENT_SYSTEM_ARCHITECTURE.md    ← هندسة النظام
│   ├── AI_DATABASE_SCHEMA.md           ← سكيما قاعدة البيانات
│   ├── FOUNDATION_ERROR_HANDLING.md    ← معالجة الأخطاء
│   ├── PROD_AGENT_PROMPT.md            ← Prompt الإنتاج
│   ├── PROMPT_QUALITY_ANALYZER.md      ← محلل جودة Prompt
│   ├── SCHEMA_EXPERT_PROMPT.md         ← خبير السكيما
│   ├── SMARTQUERY_MASTER_PROMPT.md     ← Master Prompt
│   ├── WISC_ARCHITECT_AGENT.md         ← Architect Agent
│   └── agents/                         ← Prompts الوكلاء
│       ├── MASTER_ROUTER_PROMPT.md
│       ├── 01_intent_classifier/PROMPT.md
│       ├── 02_entity_resolver/PROMPT.md
│       ├── 03_loan_advance/PROMPT.md
│       ├── 04_invoice_builder/PROMPT.md
│       ├── 05_notification_alert/PROMPT.md
│       └── 06_validation_confirm/PROMPT.md
│
├── 📁 Src/                       ← الكود المصدري (.cs)
│   ├── DatabaseTable.cs
│   ├── DatabasesRegistry.cs
│   ├── ISmartSyncEngine.cs
│   ├── MetadataQueries.cs
│   ├── SmartSyncEngine.cs
│   ├── TableColumn.cs
│   └── agents/                         ← مجلد الوكلاء الأصلي
│       └── shared/
│           ├── README.md
│           ├── schemas/
│           └── examples/
│
├── 📁 History/                   ← تاريخ الطلبات والردود
│   └── [سجل كل طلب بتنسيق JSON]
│
└── 📁 Tests/                     ← ملفات الاختبار (فارغ حالياً)
```

## 📊 الإحصائيات

| المجلد | المحتوى | العدد |
|--------|---------|-------|
| **Config/** | Postman Collections + Test Suites | 3 |
| **Docs/** | Documentation (Markdown) | 9 + 7 agents |
| **Src/** | C# Source Code + Agents | 6 + 16 items |
| **History/** | Request/Response Logs | حسب الاستخدام |
| **Tests/** | Test Files | 0 (جاهز للإضافة) |

## 🔄 نظام History

كل طلب يتم حفظه في ملف JSON يحتوي على:
```json
{
  "request_id": "req_xxx",
  "timestamp": "ISO8601",
  "user_message": "...",
  "agent_response": "...",
  "files_affected": [...]
}
```

## 🚀 كيفية الاستخدام

1. **للقراءة:** انتقل لمجلد `Docs/` لكل التوثيق
2. **للتطوير:** انتقل لمجلد `Src/` لكود المصدر
3. **للاختبار:** استخدم ملفات `Config/` في Postman
4. **للتاريخ:** شاهد مجلد `History/` لسجل الطلبات

---
**تاريخ التنظيم:** 7 أبريل 2025
C:\Program Files\PostgreSQL\18