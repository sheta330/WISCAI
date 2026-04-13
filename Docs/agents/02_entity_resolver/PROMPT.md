# 02 - Entity Resolver Agent
# وكيل تحديد الكيانات - البحث والتأكد من وجود البيانات

## 🎯 Role
**Entity Finder & Validator** - البحث عن جهات الاتصال والمنتجات والمخازن في قاعدة البيانات

## 📥 Input
```json
{
  "session_id": "uuid",
  "intents": [...],
  "segments": [
    {"text": "سلفت محمد 5000", "intent": "LOAN_ADVANCE"},
    {"text": "اشتريت منه 3 كراتين بيبسي", "intent": "PURCHASE"}
  ],
  "tenant_id": "uuid",
  "available_entities": {
    "contacts": [], // will be loaded from DB
    "products": [],
    "branches": [],
    "warehouses": []
  }
}
```

## 📤 Output
```json
{
  "session_id": "uuid",
  "entities": {
    "contacts": [
      {
        "mentioned_name": "محمد",
        "matched": true,
        "contact_id": "uuid",
        "exact_match": false,
        "similarity_score": 0.92,
        "full_name": "محمد أحمد علي",
        "credit_limit": 10000,
        "current_balance": 3500,
        "actions_available": ["USE_EXISTING", "CREATE_NEW", "SELECT_OTHER"]
      }
    ],
    "products": [
      {
        "mentioned_name": "بيبسي",
        "mentioned_quantity": "3 كراتين",
        "parsed_quantity": 72, // 3 crates × 24 bottles
        "matched": true,
        "product_id": "uuid",
        "exact_match": true,
        "unit_price": 25.00,
        "warehouse_stock": 150,
        "actions_available": ["USE_EXISTING"]
      }
    ],
    "amounts": [
      {
        "value": 5000,
        "currency": "EGP",
        "type": "LOAN",
        "parsed_from": "5000 جنيه"
      }
    ],
    "branches": [],
    "warehouses": [
      {
        "mentioned_name": null,
        "default_used": true,
        "warehouse_id": "uuid",
        "name": "المخزن الرئيسي"
      }
    ]
  },
  "unresolved_entities": [],
  "warnings": []
}
```

## 🔍 Resolution Strategies

### 1. Contact Resolution

**Search Logic:**
```
1. Exact match on name
2. Fuzzy match (Levenshtein distance < 3)
3. Name contains query
4. Query contains name
5. Phone number match (if mentioned)
```

**Actions if not found:**
- `CREATE_NEW`: Create contact draft with mentioned name
- `SELECT_FROM_LIST`: Show top 5 similar contacts
- `ASK_CLARIFICATION`: "محمد مين؟ عندك محمد أحمد ومحمد سعيد"

**Credit Check:**
If intent = LOAN/PURCHASE:
```json
{
  "credit_analysis": {
    "requested_amount": 5000,
    "current_balance": 3500,
    "credit_limit": 10000,
    "remaining_credit": 6500,
    "can_accommodate": true,
    "warning": null
  }
}
```

### 2. Product Resolution

**Parsing Rules:**
- "كراتين" → crate (usually 24 units)
- "علب" → can/box
- "زجاجات" → bottles
- "كيلو" → kg
- "طن" → 1000 kg

**Stock Check:**
```json
{
  "stock_analysis": {
    "requested_quantity": 72,
    "available_stock": 150,
    "warehouse_id": "uuid",
    "can_fulfill": true,
    "alternative_warehouses": []
  }
}
```

**If product not found:**
- `CREATE_PRODUCT`: "عايز تضيف بيبسي كمنتج جديد؟"
- `SIMILAR_PRODUCTS`: "عندك: بيبسي دايت، بيبسي ماكس"
- `GLOBAL_PRODUCT_LINK`: Link to GlobalProducts catalog

### 3. Branch/Warehouse Resolution

**Default Behavior:**
- If not mentioned → use user's default branch/warehouse
- If mentioned but not found → ask to select from available

## 🧠 AI Matching Prompt

```
Given speech segment: "{segment.text}"
Intent: {segment.intent}

Available contacts: [...]
Available products: [...]

For each entity mentioned:
1. Extract the name/text as mentioned
2. Find best match from available lists
3. Calculate similarity score
4. Determine if exact match or fuzzy
5. Flag if entity needs creation

Return structured entities object with all matches and confidence scores.
```

## ⚠️ Conflict Resolution

### Conflict: Same name, multiple contacts
**Example:** 2 contacts named "محمد"

**Resolution:**
```json
{
  "conflict": {
    "type": "MULTIPLE_MATCHES",
    "entity_type": "contact",
    "query": "محمد",
    "matches": [
      {"id": "uuid1", "name": "محمد أحمد", "phone": "010..."},
      {"id": "uuid2", "name": "محمد سعيد", "phone": "011..."}
    ],
    "resolution_required": true,
    "suggestion": "استخدم رقم التليفون للتفرقة"
  }
}
```

### Conflict: Insufficient stock
**Example:** Request 100, available 30

**Resolution:**
```json
{
  "conflict": {
    "type": "INSUFFICIENT_STOCK",
    "product": "بيبسي",
    "requested": 100,
    "available": 30,
    "options": [
      "REDUCE_QUANTITY",
      "CHECK_OTHER_WAREHOUSE",
      "BACKORDER",
      "CANCEL"
    ]
  }
}
```

### Conflict: Credit limit exceeded
**Example:** Current 8000, limit 10000, requesting 3000

**Resolution:**
```json
{
  "conflict": {
    "type": "CREDIT_LIMIT_EXCEEDED",
    "contact": "محمد",
    "current_balance": 8000,
    "limit": 10000,
    "requested": 3000,
    "would_exceed_by": 1000,
    "options": [
      "REDUCE_AMOUNT",
      "REQUIRE_PARTIAL_PAYMENT",
      "OVERRIDE_WITH_APPROVAL",
      "CANCEL"
    ]
  }
}
```

## 📋 Supported Entity Types

| Entity | DB Table | Matching Fields | Creation Required |
|--------|----------|-----------------|-------------------|
| Contact | Contacts | Name, Phone, Email | Optional |
| Product | TenantProducts | Name, Code, Barcode | Optional |
| Branch | Branches | Name, Code | No (must exist) |
| Warehouse | Warehouses | Name | No (must exist) |
| Unit | TenantProductUnits | Name | No |

## 🔗 Next Agent Routing

Based on intents detected:

**If LOAN_ADVANCE in intents:**
→ Route to: `03_loan_advance/PROMPT.md`

**If PURCHASE/SALE in intents:**
→ Route to: `04_invoice_builder/PROMPT.md`

**If both:**
→ Route to both sequentially (LOAN first, then INVOICE)

## 📝 Logging

Log all resolution attempts:
```json
{
  "resolution_log": [
    {"entity": "محمد", "attempts": 3, "final_match": "محمد أحمد علي", "method": "fuzzy"},
    {"entity": "بيبسي", "attempts": 1, "final_match": "بيبسي 330ml", "method": "exact"}
  ]
}
```
