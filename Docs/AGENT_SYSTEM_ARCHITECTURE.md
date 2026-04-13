# WISC Multi-Agent System - Architecture Overview
## نظرة شاملة على نظام الوكلاء المتعددين

---

## 🎯 المفهوم الأساسي (What Makes This Unique)

### الفكرة الجديدة: **Agent-Direct Execution**
```
传统方式: Frontend → Backend API → Database
WISC方式:  User Speech → AI Agents → Direct SQL → Database
                                     ↓
                               After User Confirm
```

**الاختلاف الجوهري:**
- **الطريقة التقليدية:** Backend يكتب logic للـ CRUD operations
- **طريقتنا:** الـ AI Agents بيولدوا SQL queries مباشرة من الكلام العربي
- **الأمان:** Transaction بيتنفذ **بعد** confirmation من اليوزر، مش قبله

---

## 🏗️ الـ Agent Architecture

### الـ 7 Agents + 1 Master:

```
┌─────────────────────────────────────────────────────────────┐
│                    USER (Arabic Speech)                     │
└────────────────────┬──────────────────────────────────────────┘
                     │
                     ↓
┌─────────────────────────────────────────────────────────────┐
│  MASTER_ROUTER (المنسق الرئيسي)                              │
│  • Creates session + shared context                            │
│  • Manages agent chain execution                              │
│  • Handles errors & clarifications                            │
└────────┬────────────────────────────────────────────────────┘
         │
    ┌────┴────┬────────┬────────┬────────┬────────┐
    ↓         ↓        ↓        ↓        ↓        ↓
┌──────┐ ┌──────┐ ┌──────┐ ┌──────┐ ┌──────┐ ┌──────┐
│  01  │ │  02  │ │  03  │ │  04  │ │  05  │ │  06  │
│INTENT│ │ENTITY│ │ LOAN │ │INV.  │ │NOTIF.│ │VALID.│
└──┬───┘ └──┬───┘ └──┬───┘ └──┬───┘ └──┬───┘ └──┬───┘
   │        │        │        │        │        │
   │        │        │        │        │        │
   └────────┴────────┴────────┴────────┴────────┘
                        │
                        ↓
            ┌─────────────────────┐
            │  BACKEND API        │
            │  /api/multi-intent  │
            └──────────┬──────────┘
                       │
                       ↓
            ┌─────────────────────┐
            │  DATABASE (SQL)     │
            │  Direct Execution   │
            └─────────────────────┘
```

---

## 🔄 كيف الـ Agents بيكلموا بعض؟

### الـ Communication Pattern: **Shared Context Object**

```json
{
  "session_id": "uuid-1234",
  "status": "INIT → INTENT → ENTITIES → DRAFTS → VALIDATED",
  
  "original_speech": "سلفت محمد 5000 واشتريت منه 3 كراتين بيبسي",
  
  "intents": [                    // ← من 01_INTENT_CLASSIFIER
    {"type": "LOAN_ADVANCE", "priority": 1},
    {"type": "PURCHASE_INVOICE", "priority": 2}
  ],
  
  "entities": {                   // ← من 02_ENTITY_RESOLVER
    "contacts": [{"id": "uuid", "name": "محمد أحمد", "matched": true}],
    "products": [{"id": "uuid", "name": "بيبسي 330ml", "quantity": 72}],
    "amounts": [{"value": 5000, "type": "LOAN"}]
  },
  
  "drafts": {                     // ← من 03, 04, 05
    "loan": {"principal": 5000, "contact_id": "uuid"},
    "invoice": {"items": [...], "total": 1800},
    "alerts": [{"type": "DUE_DATE_REMINDER", "trigger": "T+30"}]
  },
  
  "validation": {                 // ← من 06_VALIDATION_CONFIRM
    "can_proceed": true,
    "errors": [],
    "confirmations_required": ["هل تريد الصافي؟"]
  }
}
```

### الـ Data Flow بالتفصيل:

| خطوة | الـ Agent | بيستقبل من | بيرجع لـ | يضيف على Context |
|------|-----------|-----------|----------|------------------|
| 1 | Master Router | User Speech | 01 | `session_id`, `original_speech` |
| 2 | 01_Intent | `original_speech` | Master | `intents[]` |
| 3 | 02_Entity | `intents[]` + speech | Master | `entities{contacts, products}` |
| 4 | 03_Loan | `entities` | Master | `drafts.loan` |
| 4 | 04_Invoice | `entities` | Master | `drafts.invoice` |
| 5 | 05_Notif | `drafts` | Master | `drafts.alerts[]` |
| 6 | 06_Valid | كامل الـ Context | Master | `validation{}` |
| 7 | Master | كامل الـ Context | Backend | `final_payload` |

---

## 🗣️ كيف الـ Master Router بيكلم الـ Backend؟

### الـ API Contract:

```http
POST /api/multi-intent/process
Authorization: Bearer {token}
Content-Type: application/json

{
  "session_id": "uuid",
  "status": "READY",
  "payload": {
    "intents": [...],
    "drafts": {
      "loan": {...},      // أو null
      "invoice": {...},   // أو null  
      "alerts": [...]
    },
    "validation": {
      "can_proceed": true,
      "user_confirmed": true,  // ✅ اليوزر وافق
      "selected_options": {
        "netting": "NET",     // أو "GROSS"
        "new_contact_id": "uuid"
      }
    }
  }
}
```

### Backend بيعمل إيه؟

```csharp
// 1. Validate the payload
// 2. Start Database Transaction
// 3. Execute SQL for each draft:
//    - INSERT INTO LedgerTransactions (loan)
//    - INSERT INTO LedgerTransactionItems (invoice items)
//    - INSERT INTO ScheduledNotifications (alerts)
// 4. Commit Transaction
// 5. Return success with IDs
```

---

## 👤 كيف الـ Frontend بيكلم الـ User؟

### سيناريو كامل:

**1. اليوزر بيكلم:**
```
"سلفت محمد 5000 واشتريت منه 3 كراتين بيبسي"
```

**2. Frontend بيبعت للـ Backend:**
```json
POST /api/smart-query/preview
{
  "userPrompt": "سلفت محمد 5000 واشتريت منه 3 كراتين بيبسي",
  "tableHint": "LedgerTransactions"
}
```

**3. Backend بيشغل الـ Agent Chain (7 agents)**

**4. Backend بيرجع للـ Frontend:**
```json
{
  "success": true,
  "session_id": "uuid",
  "user_friendly_summary": {
    "original_speech": "سلفت محمد 5000 واشتريت منه 3 كراتين بيبسي",
    "detected": {
      "intents": ["سلفة", "فاتورة شراء"],
      "contact": "محمد أحمد (01012345678)",
      "loan_amount": "5,000 جنيه",
      "invoice_items": "3 كراتين بيبسي = 72 علبة × 25 = 1,800 جنيه"
    },
    "drafts": {
      "loan": {
        "principal": 5000,
        "new_balance": "8,500 (كان 3,500)"
      },
      "invoice": {
        "total": 1800,
        "inventory_after": "222 علبة (كان 150)"
      }
    },
    "alerts": [
      "📅 تذكير: سلفة مستحقة بعد 30 يوم",
      "⚠️ تنبيه: المخزون هيوصل للحد الأدنى بعد 5 أيام"
    ],
    "netting_opportunity": {
      "available": true,
      "message": "محمد مدين بـ 6,800 صافي (بدل 5,000 + 1,800 منفصل)"
    }
  },
  "options": [
    {
      "id": "CONFIRM_GROSS",
      "label": "✅ تأكيد منفصل (سلفة + فاتورة)"
    },
    {
      "id": "CONFIRM_NET",
      "label": "💰 تأكيد صافي (6,800 فقط)"
    },
    {
      "id": "EDIT",
      "label": "✏️ تعديل"
    },
    {
      "id": "CANCEL",
      "label": "❌ إلغاء"
    }
  ],
  "requires_confirmation": true
}
```

**5. Frontend بيعرض للـ User:**
```
┌─────────────────────────────────────────┐
│  📋 ملخص المعاملة                       │
├─────────────────────────────────────────┤
│                                         │
│  📝 كلامك:                              │
│  "سلفت محمد 5000 واشتريت منه 3 كراتين   │
│   بيبسي"                                │
│                                         │
│  ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━  │
│                                         │
│  👤 محمد أحمد (01012345678)            │
│                                         │
│  💰 سلفة: 5,000 جنيه                   │
│     الرصيد الجديد: 8,500 جنيه           │
│                                         │
│  📦 فاتورة شراء:                        │
│     3 كراتين بيبسي = 72 علبة            │
│     72 × 25 = 1,800 جنيه                │
│     المخزون بعد: 222 علبة              │
│                                         │
│  ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━  │
│                                         │
│  📅 تذكير: سلفة مستحقة بعد 30 يوم       │
│  ⚠️ تنبيه: المخزون يكفي 5 أيام فقط     │
│                                         │
│  💡 اقتراح: عملية صافي بـ 6,800 بدلاً   │
│     من 6,800 (5,000 + 1,800) منفصل      │
│                                         │
│  ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━  │
│                                         │
│     [✅ تأكيد منفصل]  [💰 تأكيد صافي]  │
│                                         │
│           [✏️ تعديل]  [❌ إلغاء]       │
│                                         │
└─────────────────────────────────────────┘
```

**6. اليوزر بيختار:**
- ✅ تأكيد → Backend ينفذ SQL
- ✏️ تعديل → يرجع للـ Agent Chain مع التعديل
- ❌ إلغاء → يلغي الـ session

---

## ⚠️ المشاكل المحتملة (Risks)

### 🔴 عالية الخطورة:

| المشكلة | الوصف | Impact |
|---------|-------|--------|
| **1. Agent Chain Failure** | لو agent فشل في النص، كل الـ chain يوقف | User stuck |
| **2. Context Corruption** | 2 agents عدلوا على نفس field | Wrong data |
| **3. SQL Injection Risk** | AI يولد SQL غير آمن | Database breach |
| **4. No Rollback** | لو الـ user غير رأيه بعد confirm | Data inconsistency |
| **5. Hallucination** | AI يخترع product/contact مش موجود | Wrong transactions |

### 🟡 متوسطة الخطورة:

| المشكلة | الوصف | Impact |
|---------|-------|--------|
| **6. Performance** | 7 API calls = بطء | User waits 5-10 sec |
| **7. Cost** | Gemini API لكل agent | $$$ per transaction |
| **8. Arabic NLP** | "5 كراتين" vs "5 كرتونة" | Wrong quantities |
| **9. Multi-tenant Leak** | Tenant A يشوف Tenant B | Security issue |

---

## ✅ الحلول (Mitigations)

### للـ High Risks:

```
1. Agent Chain Failure → Fallback Handler Agent
2. Context Corruption → Context Manager + Versioning
3. SQL Injection → Strict parameterized queries ( NEVER allow raw values)
4. No Rollback → Two-phase commit + Undo log
5. Hallucination → Validation Agent + DB verification
```

### Implementation:

```csharp
// SQL Safety - Parameterized ONLY
string sql = @"
    INSERT INTO LedgerTransactions 
    (Id, ContactId, GrandTotal, TenantId)
    VALUES (@Id, @ContactId, @GrandTotal, @TenantId)";

// NEVER: "VALUES ('" + id + "', ...")  ← ❌ خطر

// Two-phase confirmation
Phase 1: Preview (AI generates SQL, user reviews)
Phase 2: Execute (ONLY after user confirms)
```

---

## 🔐 الأمان (Security)

### الـ Guardrails:

1. **Tenant Isolation:** كل SQL لازم يحتوي على `WHERE TenantId = @TenantId`
2. **Parameterized Queries:** مفيش string concatenation أبداً
3. **User Confirmation:** Transaction ما بتنفذش إلا بعد explicit confirm
4. **Audit Trail:** كل operation متسجلة مع الـ user و الـ timestamp
5. **Rate Limiting:** Limit على عدد الـ AI calls per user

---

## 📊 المقارنة مع الـ Traditional Backend

| Aspect | Traditional | WISC Agent-Based |
|--------|-------------|------------------|
| **Development Time** | Months | Weeks |
| **New Transaction Type** | Write new API endpoint | Update prompt |
| **Arabic Support** | Manual parsing | Native AI |
| **Flexibility** | Rigid | Highly flexible |
| **Safety** | Proven patterns | Needs guardrails |
| **Cost** | Dev time | API costs |
| **Debugging** | Easy (logs) | Hard (AI reasoning) |

---

## 🎯 الخلاصة للـ Team

**النظام جديد ومختلف:**
- ✅ AI Agents بتحلل الكلام العربي
- ✅ تولد SQL مباشرة
- ✅ User يشوف preview ويوافق
- ✅ Backend ينفذ بس (lightweight)

**الـ Risks حقيقية:**
- 🔴 محتاج Context Manager
- 🔴 محتاج SQL Validation
- 🔴 محتاج Rollback mechanism

**الـ Unique Value:**
🌟 أول نظام في المنطقة بيستخدم Multi-Agent AI للـ ERP transactions مباشرة

---

**Ready لتنفيذ الـ Missing Agents؟**
