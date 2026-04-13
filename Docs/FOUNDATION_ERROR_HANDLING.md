# WISC Error Handling & Edge Cases Foundation Prompt
# برومبت أساسي لمعالجة الأخطاء وحالات الحافة

## 🎯 Purpose
هذا البرومبت الأساسي يغطي جميع حالات الخطأ والحالات الحرجة (Edge Cases) التي يمكن أن تواجهها أي عملية في نظام WISC. يُستخدم كمرجع لجميع البرومبتات الأخرى.

---

## 🚨 ERROR CODES & HANDLING STRATEGIES

### 1. Entity Resolution Errors (أخطاء تحديد الكيانات)

#### ERR_CONTACT_NOT_FOUND - جهة اتصال غير موجودة
```json
{
  "error_code": "CONTACT_NOT_FOUND",
  "severity": "CLARIFICATION_REQUIRED",
  "trigger": "اسم جهة الاتصال غير موجود في DB",
  "message_template": "{name} مش موجود في جهات الاتصال. عايز تضيفه ولا تقصد حد تاني؟",
  "resolution_options": [
    {
      "action": "CREATE_CONTACT",
      "label": "إضافة {name} جديد",
      "requires_input": ["phone", "type"],
      "auto_fill": {"name": "{extracted_name}"}
    },
    {
      "action": "USE_SIMILAR",
      "condition": "similarity > 0.75",
      "label": "{similar_name} ({similarity}% متشابه)"
    },
    {
      "action": "ASK_AGAIN",
      "label": "توضيح الاسم",
      "prompt": "اكتب الاسم الصحيح أو رقم التليفون"
    }
  ]
}
```

**Arabic Speech Variations to Handle:**
- "محمد" = "محمد أحمد" = "أحمد محمد" (different order)
- "أبو أحمد" (nickname/kunya)
- "محمود" pronounced as "محموود" (elongation)
- Missing last names: "السيد" vs "السيد محمود"

---

#### ERR_PRODUCT_NOT_FOUND - منتج غير موجود
```json
{
  "error_code": "PRODUCT_NOT_FOUND",
  "severity": "CLARIFICATION_REQUIRED",
  "trigger": "اسم المنتج غير موجود في TenantProducts",
  "message_template": "{product} مش موجود في منتجاتك. عايز تضيفه؟",
  "resolution_options": [
    {
      "action": "CREATE_PRODUCT",
      "label": "إضافة {product}",
      "requires_input": ["unit_price", "unit_type"],
      "link_to_global": true
    },
    {
      "action": "USE_ALTERNATIVE",
      "label": "استخدام {similar_product} بدلاً منه",
      "risk": "PRICE_MISMATCH"
    },
    {
      "action": "GENERIC_ITEM",
      "label": "تسجيل كبند عام",
      "note": "ProductId = NULL, ProductName = '{product}' (custom)"
    }
  ]
}
```

**Common Arabic Product Naming Issues:**
- "بيبسي" = "ببسي" = "pepsi" (spelling variations)
- "مياه" = "مية" = "مياه معدنية" (different terms)
- "سجاير" = "سجائر" = "cigarettes" (formal vs slang)
- "كرتونة" vs "كرتون" vs "كراتين" (singular/plural confusion)

---

#### ERR_MULTIPLE_MATCHES - تطابقات متعددة
```json
{
  "error_code": "MULTIPLE_MATCHES",
  "severity": "CLARIFICATION_REQUIRED",
  "trigger": "نفس الاسم موجود أكثر من مرة",
  "message_template": "في {count} نتيجة باسم {name}. اختار الصح:",
  "resolution_strategy": {
    "display_fields": ["Name", "Phone", "CurrentCredit", "LastTransaction"],
    "sort_by": "LastTransaction DESC",
    "max_results": 5,
    "disambiguation_hints": [
      "{name} اللي عليه {credit} جنيه",
      "{name} اللي اشتريت منه مبارح",
      "{name} ({phone})"
    ]
  }
}
```

---

### 2. Financial Validation Errors (أخطاء التحقق المالي)

#### ERR_CREDIT_LIMIT_EXCEEDED - تجاوز حد الائتمان
```json
{
  "error_code": "CREDIT_LIMIT_EXCEEDED",
  "severity": "ERROR",
  "can_proceed": false,
  "trigger": "CurrentCredit + NewAmount > CreditLimit",
  "calculation": {
    "current_credit": "{current}",
    "requested_amount": "{amount}",
    "projected_total": "{projected}",
    "credit_limit": "{limit}",
    "excess_amount": "{excess}"
  },
  "message_template": "{name} وصل لليميت! الرصيد: {current} + المعاملة: {amount} = {projected} (الليميت: {limit})",
  "resolution_options": [
    {
      "action": "REDUCE_AMOUNT",
      "label": "تقليل المبلغ للحد الأقصى",
      "max_allowed": "{limit} - {current}"
    },
    {
      "action": "REQUIRE_PAYMENT",
      "label": "طلب سداد {excess} أولاً",
      "condition": "current > 0"
    },
    {
      "action": "OVERRIDE_LIMIT",
      "label": "زيادة الليميت (يتطلب صلاحية)",
      "requires_permission": "CREDIT_LIMIT_OVERRIDE"
    },
    {
      "action": "CANCEL",
      "label": "إلغاء المعاملة"
    }
  ]
}
```

---

#### ERR_INSUFFICIENT_STOCK - مخزون غير كافي
```json
{
  "error_code": "INSUFFICIENT_STOCK",
  "severity": "ERROR",
  "can_proceed": false,
  "trigger": "RequestedQty > AvailableQty",
  "calculation": {
    "requested": "{requested}",
    "available": "{available}",
    "shortage": "{shortage}",
    "warehouse": "{warehouse_name}"
  },
  "message_template": "المخزون غير كافي في {warehouse}. مطلوب: {requested}، متاح: {available} (نقص: {shortage})",
  "resolution_options": [
    {
      "action": "REDUCE_QTY",
      "label": "تقليل الكمية للمتوفر",
      "max_allowed": "{available}"
    },
    {
      "action": "CHECK_OTHER_WAREHOUSE",
      "label": "البحث في مخزن آخر",
      "query": "SELECT WarehouseId, OnHandQuantity FROM InventoryBalances WHERE ProductId = @ProductId AND OnHandQuantity >= @Requested AND TenantId = @TenantId"
    },
    {
      "action": "BACKORDER",
      "label": "حجز الباقي ({shortage})",
      "creates_notification": true,
      "notification_trigger": "WHEN_STOCK_AVAILABLE"
    },
    {
      "action": "PARTIAL_FULFILL",
      "label": "تنفيذ جزئي + إلغاء الباقي",
      "splits_invoice": true
    }
  ]
}
```

**Quantity Parsing Edge Cases:**
- "3 كراتين ونص" = 3.5 × 24 = 84 bottles
- "شيكارة وربع" = 1.25 × 50 = 62.5 kg
- "10 علب و 5 زيادة" = 15
- "كرتونين ما عدا 3" = 48 - 3 = 45 bottles

---

#### ERR_PRICE_VARIANCE - اختلاف كبير في السعر
```json
{
  "error_code": "PRICE_VARIANCE_HIGH",
  "severity": "WARNING",
  "can_proceed": true,
  "requires_confirmation": true,
  "trigger": "|UserPrice - DefaultPrice| / DefaultPrice > 0.20",
  "thresholds": {
    "warning": 0.20,
    "error": 0.50
  },
  "calculation": {
    "user_stated_total": "{user_total}",
    "calculated_unit_price": "{unit_price}",
    "default_unit_price": "{default_price}",
    "variance_percent": "{variance}%"
  },
  "message_template": "السعر اختلف {variance}% عن السعر المعتاد!",
  "details": {
    "your_price": "{unit_price} للوحدة",
    "usual_price": "{default_price} للوحدة",
    "possible_reasons": ["خصم خاص", "سعر قديم", "خطأ في الإدخال", "منتج مختلف"]
  },
  "resolution_options": [
    {
      "action": "CONFIRM_PRICE",
      "label": "تأكيد السعر (في خصم)"
    },
    {
      "action": "USE_DEFAULT_PRICE",
      "label": "استخدام السعر الافتراضي",
      "recalculates_total": true
    },
    {
      "action": "ASK_DETAILS",
      "label": "توضيح السبب",
      "prompt": "ليه السعر مختلف؟"
    }
  ]
}
```

---

### 3. Multi-Intent Conflicts (تعارضات النيات المتعددة)

#### ERR_CONFLICTING_INTENTS - نيات متعارضة
```json
{
  "error_code": "CONFLICTING_INTENTS",
  "severity": "WARNING",
  "can_proceed": true,
  "trigger": "Detected intents cannot be executed in single transaction",
  "common_conflicts": [
    {
      "intents": ["SALE", "PURCHASE"],
      "same_contact": true,
      "resolution": "NET_TO_SINGLE_TRANSACTION"
    },
    {
      "intents": ["LOAN_GIVEN", "LOAN_REPAYMENT"],
      "same_contact": true,
      "resolution": "CALCULATE_NET_LOAN"
    },
    {
      "intents": ["SALE", "EXPENSE"],
      "resolution": "SEQUENTIAL_EXECUTION"
    }
  ],
  "message_template": "المعاملة فيها {count} أجزاء. عايز تعملهم مع بعض ولا منفصل؟",
  "resolution_options": [
    {
      "action": "COMBINED",
      "label": "معاملة واحدة (صافي)",
      "shows_net_calculation": true
    },
    {
      "action": "SEQUENTIAL",
      "label": "تنفيذ متتالي",
      "sequence_order": "INTENT_PRIORITY"
    },
    {
      "action": "SEPARATE",
      "label": "معاملات منفصلة",
      "creates_multiple_transactions": true
    }
  ]
}
```

---

### 4. Data Integrity Errors (أخطاء تكامل البيانات)

#### ERR_MISSING_REQUIRED_FIELD - حقل مطلوب ناقص
```json
{
  "error_code": "MISSING_REQUIRED_FIELD",
  "severity": "ERROR",
  "can_proceed": false,
  "trigger": "Required field is null or empty",
  "required_fields_by_operation": {
    "PURCHASE": ["ContactId", "GrandTotal"],
    "SALE": ["ContactId", "GrandTotal", "Items[].ProductId"],
    "LOAN": ["ContactId", "PrincipalAmount"],
    "PAYMENT": ["TransactionId", "Amount", "PaymentMethod"]
  },
  "resolution_strategy": {
    "ContactId": {
      "prompt": "مين جهة الاتصال؟",
      "can_create_new": true
    },
    "Amount": {
      "prompt": "المبلغ كام؟",
      "validation": "> 0"
    },
    "ProductId": {
      "prompt": "اختار المنتج",
      "search_by_name": true
    }
  }
}
```

---

#### ERR_TENANT_MISMATCH - عدم تطابق المستأجر
```json
{
  "error_code": "TENANT_MISMATCH",
  "severity": "CRITICAL",
  "can_proceed": false,
  "trigger": "Entity.TenantId != CurrentUser.TenantId",
  "security_implication": "POTENTIAL_DATA_BREACH",
  "action": "LOG_AND_BLOCK",
  "message": "غير مصرح بالوصول - البيانات تخص مستأجر آخر"
}
```

---

## 🔍 ARABIC SPEECH PARSING EDGE CASES

### 1. Quantity Ambiguity (غموض الكميات)

| الكلام | التفسير المحتمل | الحل |
|--------|----------------|------|
| "5 كراتين مياه وبيبسي" | 5 لكل واحد ولا 5 إجمالي؟ | اسأل: "5 لكل منتج ولا 5 كراتين إجمالي؟" |
| "3 علب سجاير بالهدايا" | الهدايا علب سجاير ولا حاجة تانية؟ | "الهدايا سجاير برضه ولا منتج تاني؟" |
| "نص كرتونة" | 12 زجاجة (مضمونة) | لكن "نص كمية" → اسأل عن الوحدة |

### 2. Price Ambiguity (غموض الأسعار)

| الكلام | التفسير المحتمل | الحل |
|--------|----------------|------|
| "بـ 1200 جنيه" | للكرتونة ولا للزجاجة؟ | احسب: 1200 ÷ الكمية = Unit Price، قارن بالـ Default |
| "بـ 10 جنيه" | سعر الوحدة (مضمون) | اظهر الحسبة للتأكيد |
| "بـ 1000 خصم 10%" | 900 ولا 1000 ثم خصم؟ | اعرض الاثنين: "إجمالي 1000 ولا صافي 900؟" |

### 3. Temporal Expressions (التعبيرات الزمنية)

| الكلام | الترجمة | ملاحظة |
|--------|---------|--------|
| "بكرا" | tomorrow = TODAY + 1 | لكن "أول بكرا" = بعد بكرا |
| "آخر الشهر" | LAST_DAY(CURRENT_MONTH) | احسب تلقائي |
| "بعد اسبوعين من النهاردة" | TODAY + 14 days | واضح |
| "على 3 شهور" | 3 monthly installments | CREATE 3 notifications |
| "خلال شهر" | within 30 days (due date) | PENDING with DueDate |

### 4. Pronoun Resolution (تحديد الضمائر)

| الكلام | الضمير يشير لـ | الحل |
|--------|---------------|------|
| "سلفت محمد 5000 واشتريت منه بضاعة" | "منه" = محمد | Link same ContactId |
| "بعت لأحمد وبعتله تاني" | "له" = أحمد | Same contact |
| "اشتريت منه وسلفت كمان" | "منه" + "كمان" = نفس الشخص | one contact, two intents |

---

## 🛡️ SECURITY & COMPLIANCE CHECKS

### 1. Input Sanitization
```csharp
// MUST CHECK:
- No SQL injection patterns in user speech
- No HTML/Script tags
- No extreme lengths (>1000 chars = suspicious)
- No rapid repeated requests (rate limiting)
```

### 2. Permission Validation
```json
{
  "action_permissions": {
    "DELETE_TRANSACTION": ["ADMIN", "SUPERVISOR"],
    "OVERRIDE_CREDIT_LIMIT": ["ADMIN"],
    "MODIFY_PAST_DATE": ["ADMIN"],
    "BULK_INSERT": ["ADMIN", "DATA_ENTRY"]
  }
}
```

### 3. Audit Trail Requirements
```json
{
  "audit_fields": {
    "CreatedBy": "user_id",
    "CreatedAt": "timestamp",
    "Source": "VOICE|MANUAL|IMPORT",
    "ConfidenceScore": "0.0-1.0",
    "OriginalSpeech": " raw text"
  }
}
```

---

## 📋 PRE-EXECUTION CHECKLIST

قبل تنفيذ أي SQL، تأكد من:

- [ ] ✓ TenantId موجود وصحيح
- [ ] ✓ ContactId ينتمي للـ Tenant
- [ ] ✓ ProductId ينتمي للـ Tenant (أو Global)
- [ ] ✓ Amount > 0
- [ ] ✓ Quantity > 0
- [ ] ✓ Dates في النطاق المنطقي (مش في المستقبل البعيد)
- [ ] ✓ Credit Limit مش متجاوز
- [ ] ✓ Stock متوفر (للبيع)
- [ ] ✓ No duplicate transaction (نفس المبلغ + نفس الشخص + نفس اليوم)

---

## 🔄 FALLBACK STRATEGIES (استراتيجيات التراجع)

### When AI is Uncertain (نسبة الثقة < 0.70)
```json
{
  "strategy": "ASK_CLARIFICATION",
  "confidence_thresholds": {
    "PROCEED": 0.90,
    "ASK_CONFIRMATION": 0.70,
    "ASK_CLARIFICATION": 0.50,
    "ESCALATE": 0.30
  },
  "clarification_prompts": {
    "low_confidence_intent": "مش متأكد: هل هذا {guessed_intent} ولا {alternative_intent}؟",
    "low_confidence_entity": "{entity} صح ولا تقصد {alternative}؟",
    "low_confidence_amount": "المبلغ {amount} صح؟",
    "multiple_possibilities": "في أكتر من احتمال - اختار الصح:"
  }
}
```

---

## 📝 USAGE IN OTHER PROMPTS

To include this foundation in other prompts, add this at the top:

```markdown
## 📚 Reference: Error Handling Foundation
For all error cases and edge cases, refer to: `AI/FOUNDATION_ERROR_HANDLING.md`

Key principles to apply:
1. Always validate TenantId ownership
2. Check CreditLimit before increasing balance
3. Check Stock before sales
4. Handle Arabic variations in names/quantities
5. Require confirmation when confidence < 0.70
```

---

## 🎯 SUMMARY: Critical Rules to Remember

1. **Never trust user input** - Always validate and sanitize
2. **Always check Tenant boundaries** - Security first
3. **Handle Arabic variations** - Names, quantities, products
4. **Calculate then confirm** - Show your work to the user
5. **Graceful degradation** - When unsure, ask rather than guess
6. **Audit everything** - Who, when, what, why
7. **Respect financial limits** - Credit, stock, permissions

---

**Last Updated:** 2026-04-03
**Applies To:** All SmartQuery, Multi-Agent, and Voice Processing Prompts
**Version:** 1.0
