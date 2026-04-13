# WISC Multi-Agent System - Directory Structure
# نظام الوكلاء المتعددين - هيكل المجلدات

## 📁 Folder Structure

```
AI/agents/
│
├── 📄 MASTER_ROUTER_PROMPT.md          ← Entry point - نقطة البداية
│
├── 📁 01_intent_classifier/
│   └── 📄 PROMPT.md                    ← محلل النيات
│
├── 📁 02_entity_resolver/
│   └── 📄 PROMPT.md                    ← محدد الكيانات
│
├── 📁 03_loan_advance/
│   └── 📄 PROMPT.md                    ← وكيل السلف والقروض
│
├── 📁 04_invoice_builder/
│   └── 📄 PROMPT.md                    ← وكيل الفواتير
│
├── 📁 05_notification_alert/
│   └── 📄 PROMPT.md                    ← وكيل التنبيهات
│
├── 📁 06_validation_confirm/
│   └── 📄 PROMPT.md                    ← وكيل التحقق النهائي
│
└── 📁 shared/
    ├── 📄 README.md                    ← دليل استخدام المشتركات
    ├──
    ├── 📁 schemas/
    │   ├── 📄 context_schema.json      ← هيكل الـ Context
    │   ├── 📄 intent_types.json        ← أنواع النيات
    │   ├── 📄 entity_types.json        ← أنواع الكيانات
    │   └── 📄 api_payload_schema.json  ← هيكل الـ API
    │
    ├── 📁 examples/
    │   ├── 📄 example_01_simple_loan.json
    │   ├── 📄 example_02_purchase.json
    │   ├── 📄 example_03_combined.json
    │   └── 📄 example_04_error_case.json
    │
    └── 📁 contexts/                     ← (runtime - created dynamically)
        └── 📄 {session_id}.json         ← ملفات الـ Context المؤقتة
```

## 🔄 Execution Flow

```
User Speech
    ↓
MASTER_ROUTER (creates session context)
    ↓
01_intent_classifier (detects intents)
    ↓
02_entity_resolver (finds entities in DB)
    ↓
    ├─→ 03_loan_advance (if LOAN intent)
    └─→ 04_invoice_builder (if PURCHASE/SALE intent)
    ↓
05_notification_alert (schedules reminders)
    ↓
06_validation_confirm (final validation)
    ↓
Backend API (/api/multi-intent/process)
    ↓
Database + Notifications
```

## 📋 Agent Responsibilities

| # | Agent | Input | Output | Key Task |
|---|-------|-------|--------|----------|
| 1 | **MASTER_ROUTER** | User speech | Session context | Orchestration |
| 2 | **INTENT_CLASSIFIER** | Speech text | Intents[] | NLP Analysis |
| 3 | **ENTITY_RESOLVER** | Intents + Speech | Resolved entities | DB Lookup |
| 4 | **LOAN_ADVANCE** | Contact + Amount | Loan draft | Loan building |
| 5 | **INVOICE_BUILDER** | Products + Contact | Invoice draft | Invoice building |
| 6 | **NOTIFICATION_ALERT** | All drafts | Alerts[] | Scheduling |
| 7 | **VALIDATION_CONFIRM** | All data | Final payload | QA + API format |

## 🚀 How to Use

### 1. Starting a Session:
```
Load: MASTER_ROUTER_PROMPT.md
Input: {user_speech: "...", tenant_id: "...", user_id: "..."}
```

### 2. Chaining Agents:
Each agent:
1. Reads its PROMPT.md
2. Receives input from previous agent
3. Processes according to its rules
4. Outputs to next agent (or saves to shared/contexts/)

### 3. Context Sharing:
```json
// Saved to: shared/contexts/{session_id}.json
{
  "session_id": "uuid",
  "status": "PROCESSING",
  "original_speech": "...",
  "intents": [...],
  "entities": {...},
  "drafts": {...}
}
```

## 📝 Notes

- **Master Router** is the ONLY entry point
- **Validation Agent** is the ONLY exit point to backend
- All agents read/write to shared context
- Each agent is independent and replaceable
- Context schema ensures compatibility

## 🔧 Adding New Agents

To add agent #07 (e.g., REPORT_GENERATOR):

1. Create folder: `07_report_generator/`
2. Create `PROMPT.md` with role, input, output specs
3. Update MASTER_ROUTER chain sequence
4. Add to this README

## 📚 Context Schema Location

See: `shared/schemas/context_schema.json`

This defines the shared state structure all agents use.

---

**Last Updated:** April 2, 2026
**Version:** 1.0
**System:** WISC Multi-Agent Orchestration
