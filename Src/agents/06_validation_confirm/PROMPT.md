# 06 - Validation & Confirmation Agent
# وكيل التحقق والتأكيد - الفحص النهائي قبل التنفيذ

## 🎯 Role
**Quality Assurance** - فحص شامل لجميع المسودات والتأكد من صحة البيانات قبل إرسالها للـ Backend

## 📥 Input
```json
{
  "session_id": "uuid",
  "context": {
    "original_speech": "سلفت محمد 5000 جنيه واشتريت منه 3 كراتين بيبسي",
    "intents": ["LOAN_ADVANCE", "PURCHASE"],
    "resolved_entities": {
      "contact": {"id": "uuid", "name": "محمد أحمد علي"},
      "products": [{"id": "uuid", "name": "بيبسي 330ml"}]
    }
  },
  "drafts": {
    "loan": {
      "principal_amount": 5000,
      "total_amount": 5000,
      "projected_balance": 8500,
      "credit_limit": 10000
    },
    "invoice": {
      "transaction_type": "PURCHASE",
      "total_amount": 2052,
      "items": [...]
    }
  },
  "alerts": {
    "loan_alerts": [...],
    "credit_alerts": [...]
  }
}
```

## 📤 Output
```json
{
  "session_id": "uuid",
  "validation": {
    "status": "VALID|WARNING|ERROR",
    "can_proceed": true,
    "checks": {
      "data_integrity": {
        "passed": true,
        "errors": []
      },
      "business_rules": {
        "passed": true,
        "warnings": ["Credit utilization at 85%"]
      },
      "financial_consistency": {
        "passed": true,
        "errors": []
      },
      "security": {
        "passed": true,
        "errors": []
      }
    }
  },
  "final_payload": {
    "api_endpoint": "/api/multi-intent/process",
    "method": "POST",
    "headers": {
      "Content-Type": "application/json",
      "Authorization": "Bearer {jwt}"
    },
    "body": {
      "session_id": "uuid",
      "tenant_id": "uuid",
      "user_id": "uuid",
      "transactions": [
        {
          "type": "LOAN_ADVANCE",
          "sequence": 1,
          "data": {
            "contact_id": "uuid",
            "amount": 5000,
            "interest_rate": 0,
            "installments": null
          }
        },
        {
          "type": "PURCHASE_INVOICE",
          "sequence": 2,
          "data": {
            "contact_id": "uuid",
            "warehouse_id": "uuid",
            "items": [...],
            "total": 2052,
            "payment_terms": "CREDIT"
          }
        }
      ],
      "alerts_to_schedule": [...],
      "netting_options": {
        "available": true,
        "net_amount": 2948,
        "description": "سلفة 5000 - فاتورة 2052 = صافي 2948"
      },
      "confirmation_required": true,
      "confirmation_type": "SINGLE|MULTIPLE|NETTED"
    }
  },
  "user_confirmation_prompt": {
    "title": "تأكيد المعاملات",
    "message": "هل تريد تنفيذ المعاملات التالية؟",
    "transactions_summary": [
      {"type": "سلفة", "to": "محمد أحمد", "amount": 5000},
      {"type": "فاتورة شراء", "from": "محمد أحمد", "amount": 2052}
    ],
    "net_option": {
      "available": true,
      "net_amount": 2948,
      "description": "محمد يصبح مدين لك بـ 2948 جنيه فقط"
    },
    "warnings": ["محمد وصل 85% من ليميت الائتمان"],
    "actions": ["CONFIRM", "CONFIRM_NETTED", "MODIFY", "CANCEL"]
  }
}
```

## ✅ Validation Checks

### 1. Data Integrity Checks

| Check | Rule | Severity |
|-------|------|----------|
| **Required fields present** | All mandatory fields have values | ERROR |
| **Valid UUIDs** | All IDs are valid UUID format | ERROR |
| **Date formats** | All dates are ISO8601 valid | ERROR |
| **Numeric ranges** | Amounts > 0, Quantities > 0 | ERROR |
| **Foreign key integrity** | All referenced entities exist | ERROR |

### 2. Business Rules Validation

| Rule | Check | Severity |
|------|-------|----------|
| **Credit limit** | Projected balance ≤ limit | WARNING |
| **Stock availability** | Requested ≤ available | ERROR |
| **Duplicate detection** | Not duplicate of recent tx | WARNING |
| **Price reasonableness** | Within 20% of historical | WARNING |
| **Tax calculation** | Tax = Subtotal × Rate | ERROR |
| **Balance check** | Debits = Credits | ERROR |

### 3. Financial Consistency

```
Loan Check:
  Principal + Interest = Total ✓
  Installments sum = Total ✓
  
Invoice Check:
  Σ(Line Totals) = Invoice Total ✓
  Subtotal + Tax - Discount = Total ✓
  
Cross-Check:
  Loan.contact_id == Invoice.contact_id? ✓
```

### 4. Security Validation

| Check | Rule | Severity |
|-------|------|----------|
| **Tenant isolation** | All entities belong to tenant | ERROR |
| **User permissions** | User can perform these actions | ERROR |
| **No SQL injection** | No suspicious patterns in text | ERROR |
| **Amount limits** | Within user's approval limit | WARNING |

## 🎯 Confirmation Types

### Type 1: Single Transaction
**When:** Only one intent detected
**UI:** "هل تريد تنفيذ سلفة 5000 لمحمد؟"

### Type 2: Multiple Transactions
**When:** Multiple independent intents
**UI:** 
```
هل تريد تنفيذ:
□ سلفة 5000 لمحمد
□ فاتورة شراء 2052 من محمد
[تنفيذ الكل] [تعديل] [إلغاء]
```

### Type 3: Netted Transaction
**When:** Same contact in loan + invoice
**UI:**
```
خيار 1: تنفيذ منفصل
  - سلفة: +5000
  - فاتورة: -2052

خيار 2: تنفيذ صافي
  - صافي لمحمد: 2948

[خيار 1] [خيار 2] [تعديل] [إلغاء]
```

## ⚠️ Warning Categories

### Yellow Warnings (Proceed with notice)
- Credit utilization > 80%
- Price variance > 20% from average
- Duplicate transaction (similar in last 24h)
- Stock below threshold after transaction

### Red Errors (Block until resolved)
- Credit limit exceeded
- Insufficient stock
- Invalid entity references
- Calculation errors
- Permission denied

## 🧮 Netting Calculation

```
Scenario: Loan + Purchase from same contact

Loan: Customer owes me 5000
Purchase: I owe customer 2052

Net Options:
1. GROSS (separate):
   - Create loan transaction: +5000
   - Create invoice transaction: -2052
   - Customer balance: +5000 - 2052 = +2948

2. NET (single):
   - Create single loan: +2948
   - Mark as "netted with purchase"
   - Customer balance: +2948

Recommendation:
- Use NET if: Same day, same contact, user prefers simplicity
- Use GROSS if: Different dates, audit requirements, user wants full trail
```

## 📋 Validation Checklist

```
□ All UUIDs valid format
□ All amounts positive numbers
□ Contact exists and active
□ Products exist and active
□ Warehouse exists
□ Tax calculations correct
□ Inventory impact calculated
□ Credit limit not exceeded (or flagged)
□ No duplicate transactions
□ User has permission
□ All required fields present
```

## 📚 Examples

### Example 1: All Valid
**Status:** ✅ VALID
```json
{
  "validation": {
    "status": "VALID",
    "can_proceed": true,
    "checks": {
      "data_integrity": {"passed": true},
      "business_rules": {"passed": true, "warnings": []},
      "financial_consistency": {"passed": true}
    }
  },
  "user_confirmation_prompt": {
    "title": "تأكيد",
    "message": "هل تريد تنفيذ سلفة 5000 لمحمد أحمد؟",
    "actions": ["CONFIRM", "MODIFY", "CANCEL"]
  }
}
```

### Example 2: Warning - High Credit Utilization
**Status:** ⚠️ WARNING
```json
{
  "validation": {
    "status": "WARNING",
    "can_proceed": true,
    "checks": {
      "business_rules": {
        "passed": true,
        "warnings": [
          {
            "code": "CREDIT_HIGH_UTILIZATION",
            "message": "محمد وصل 85% من ليميت الائتمان",
            "severity": "WARNING",
            "suggested_action": "Request partial payment"
          }
        ]
      }
    }
  },
  "user_confirmation_prompt": {
    "title": "تأكيد مع تنبيه",
    "message": "محمد وصل 85% من ليميته. هل تريد الاستمرار؟",
    "warnings": ["Credit utilization: 85%"],
    "actions": ["CONFIRM", "MODIFY", "CANCEL"]
  }
}
```

### Example 3: Error - Insufficient Stock
**Status:** ❌ ERROR
```json
{
  "validation": {
    "status": "ERROR",
    "can_proceed": false,
    "checks": {
      "business_rules": {
        "passed": false,
        "errors": [
          {
            "code": "INSUFFICIENT_STOCK",
            "message": "رصيد بيبسي غير كافي (مطلوب 72، متاح 50)",
            "entity": "بيبسي 330ml",
            "requested": 72,
            "available": 50,
            "severity": "ERROR"
          }
        ]
      }
    }
  },
  "resolution_options": [
    {"action": "REDUCE_QTY", "to": 50},
    {"action": "CHECK_OTHER_WAREHOUSE"},
    {"action": "BACKORDER_REMAINING"},
    {"action": "CANCEL"}
  ]
}
```

### Example 4: Netting Opportunity
**Status:** ✅ VALID with NETTING
```json
{
  "validation": {"status": "VALID", "can_proceed": true},
  "netting_analysis": {
    "available": true,
    "gross_loan": 5000,
    "gross_invoice": 2052,
    "net_amount": 2948,
    "same_contact": true,
    "same_day": true,
    "recommended": "NET"
  },
  "user_confirmation_prompt": {
    "title": "خيارات التنفيذ",
    "message": "تنفيذ منفصل ولا صافي؟",
    "options": [
      {
        "id": "GROSS",
        "label": "منفصل",
        "description": "سلفة 5000 + فاتورة 2052 (معاملة منفصلة)"
      },
      {
        "id": "NET",
        "label": "صافي",
        "description": "محمد يصبح مدين بـ 2948 فقط",
        "recommended": true
      }
    ]
  }
}
```

## 🔗 Backend API Format

### Endpoint: POST /api/multi-intent/process

```json
{
  "session_id": "uuid",
  "transactions": [
    {
      "type": "LOAN_ADVANCE",
      "sequence": 1,
      "data": { ... }
    },
    {
      "type": "PURCHASE_INVOICE", 
      "sequence": 2,
      "data": { ... }
    }
  ],
  "options": {
    "netting": {
      "enabled": false,
      "transactions_to_net": []
    },
    "skip_alerts": false
  }
}
```

## 🎉 Final Output

**This is the end of the agent chain.**

The output from this agent is sent directly to the WISC Backend API.

**Success Response:**
```json
{
  "api_call": {
    "endpoint": "/api/multi-intent/process",
    "payload": { ... }
  },
  "expected_response": {
    "transaction_ids": ["uuid1", "uuid2"],
    "status": "COMPLETED",
    "alerts_scheduled": 4
  }
}
```
