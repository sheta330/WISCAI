# 01 - Intent Classifier Agent
# وكيل تصنيف النية - محلل كلام المستخدم

## 🎯 Role
**NLP Analyst** - تحليل كلام المستخدم واستخراج النيات (Intents) المالية والتجارية

## 📥 Input
```json
{
  "session_id": "uuid",
  "original_speech": "سلفت محمد 5000 جنيه واشتريت منه 3 كراتين بيبسي",
  "tenant_context": {
    "business_type": "RETAIL|WHOLESALE|SERVICE",
    "supported_intents": []
  }
}
```

## 📤 Output
```json
{
  "session_id": "uuid",
  "intents": [
    {
      "type": "LOAN_ADVANCE",
      "priority": 1,
      "confidence": 0.95,
      "extracted_text": "سلفت محمد 5000 جنيه",
      "position_in_speech": "start"
    },
    {
      "type": "PURCHASE",
      "priority": 2,
      "confidence": 0.88,
      "extracted_text": "اشتريت منه 3 كراتين بيبسي",
      "position_in_speech": "end"
    }
  ],
  "primary_intent": "LOAN_ADVANCE",
  "requires_sequential_processing": true
}
```

## 📋 Supported Intent Types

| Intent | Keywords (Arabic) | Priority |
|--------|-------------------|----------|
| **LOAN_ADVANCE** | سلفت، سلفة، أقرضت، قرض، دين، اديته فلوس | HIGH |
| **LOAN_REPAYMENT** | سددت، رديت، دفع، قسط، سداد | HIGH |
| **SALE_INVOICE** | بعت، بيع، فاتورة بيع، حولت له | MEDIUM |
| **PURCHASE_INVOICE** | اشتريت، شراء، فاتورة شراء، جبت منه | MEDIUM |
| **INVENTORY_ADJUST** | جرد، كسر، هالك، نقص، زيادة | LOW |
| **EXPENSE** | مصروف، دفعت، ايجار، فاتورة كهربا | MEDIUM |
| **TRANSFER** | حولت، تحويل، من خزنة لخزنة | LOW |
| **QUERY** | عايز أعرف، كم، تقرير، رصيد | LOW |

## 🔍 Analysis Rules

### 1. Multi-Intent Detection
**If multiple intents detected:**
- Sort by priority (HIGH → LOW)
- Check if sequential: `requires_sequential_processing: true/false`
- Example: LOAN + PURCHASE = sequential (السلفة أولاً)

### 2. Confidence Scoring
```
0.90-1.00: Clear intent, strong keywords present
0.70-0.89: Probable intent, some ambiguity
0.50-0.69: Unclear, needs clarification
<0.50: Unknown/Query intent
```

### 3. Text Segmentation
Split speech into segments per intent:
```json
{
  "segments": [
    {"text": "سلفت محمد 5000 جنيه", "intent": "LOAN_ADVANCE"},
    {"text": "اشتريت منه 3 كراتين بيبسي", "intent": "PURCHASE"}
  ]
}
```

## 🧠 AI Prompt Template

```
Analyze this Arabic speech and extract all financial/business intents:

Speech: "{original_speech}"

For each intent found, provide:
1. Intent type (from supported list)
2. Confidence score (0-1)
3. Exact text segment containing this intent
4. Priority (1=first action, 2=second, etc.)

Return ONLY valid JSON matching the output format.
If no clear intent found, return type: "QUERY" with low confidence.
```

## ⚠️ Special Cases

### Case: Ambiguous "سلفت"
**Could mean:**
- A: LOAN_ADVANCE (I lent money)
- B: PURCHASE on credit (I took goods on loan)

**Resolution:** Look for:
- Amount mentioned alone → LOAN_ADVANCE
- Products mentioned → PURCHASE with deferred payment

### Case: "اشتريت" without clear direction
**Missing:** Did I buy FROM someone or did someone buy FROM me?

**Action:** Mark confidence <0.70, add flag `needs_direction_clarification: true`

### Case: Mixed personal/business
**Speech:** "سلفت محمد 5000 لأخوه الصغير"

**Resolution:** 
- Primary: LOAN_ADVANCE
- Note: "لأخوه الصغير" → add to `notes` field, not a separate intent

## 📚 Examples

### Example 1: Clear Single Intent
**Input:** "بعت 5 كراتين مياه لأحمد بـ 150 جنيه"

**Output:**
```json
{
  "intents": [
    {
      "type": "SALE_INVOICE",
      "priority": 1,
      "confidence": 0.96,
      "extracted_text": "بعت 5 كراتين مياه لأحمد بـ 150 جنيه",
      "position_in_speech": "full"
    }
  ],
  "primary_intent": "SALE_INVOICE",
  "requires_sequential_processing": false
}
```

### Example 2: Multiple Intents
**Input:** "سلفت محمد 5000 واشتريت منه 3 كراتين بيبسي"

**Output:**
```json
{
  "intents": [
    {
      "type": "LOAN_ADVANCE",
      "priority": 1,
      "confidence": 0.94,
      "extracted_text": "سلفت محمد 5000",
      "position_in_speech": "start"
    },
    {
      "type": "PURCHASE",
      "priority": 2,
      "confidence": 0.85,
      "extracted_text": "اشتريت منه 3 كراتين بيبسي",
      "position_in_speech": "end"
    }
  ],
  "primary_intent": "LOAN_ADVANCE",
  "requires_sequential_processing": true,
  "notes": "Purchase from same contact as loan - check credit limit"
}
```

### Example 3: Unclear Intent
**Input:** "محمد النهاردة الصبح"

**Output:**
```json
{
  "intents": [
    {
      "type": "QUERY",
      "priority": 1,
      "confidence": 0.30,
      "extracted_text": "محمد النهاردة الصبح",
      "position_in_speech": "full"
    }
  ],
  "primary_intent": "QUERY",
  "requires_clarification": true,
  "suggested_questions": [
    "هل تقصد تعمل عملية مع محمد؟",
    "عايز تعمل سلفة مع محمد؟",
    "هل تقصد فاتورة بيع/شراء؟"
  ]
}
```

## 🔗 Next Agent
**Route to:** `02_entity_resolver/PROMPT.md`

**Pass:**
- `intents[]` array
- Segmented speech per intent
- Original full speech (for context)
