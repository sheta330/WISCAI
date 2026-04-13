# WISC Mind - AI Database Schema

# مخطط قاعدة بيانات "عقل WISC"

## 🎯 الهدف (Purpose)

هذه قاعدة البيانات معزولة تماماً عن الـ ERP الأساسي. وظيفتها هي العمل كـ "ذاكرة طويلة وقصيرة المدى" لوكلاء الذكاء الاصطناعي (AI Agents).

**المحرك المقترح:** PostgreSQL (مع تفعيل pgvector) أو MongoDB.
_(الشرح أدناه مكتوب بصيغة تدعم العلاقات والـ JSON في نفس الوقت)_

---

## 🗄️ الجداول الأساسية (Core Tables/Collections)

### 1. جدول `DatabaseSchemas` (خريطة الداتا بيز الأساسية)

هذا الجدول يحتفظ بوصف جداول الـ ERP عشان الـ Agent يقراها بدل ما تكون Hardcoded في البرومبت.

- **Id**: UUID
- **TableName**: اسم الجدول في الـ ERP (مثال: `LedgerTransactions`)
- **TableDescription**: وصف الجدول (مثال: "يحتوي على الفواتير والسلف")
- **ColumnsJson**: (JSON) يحتوي على أسماء الأعمدة وأنواعها.
- **RelationshipsJson**: (JSON) العلاقات مع الجداول الأخرى (Foreign Keys).
- **IsActive**: Boolean
- **LastSyncedAt**: تاريخ آخر تحديث من الـ ERP الحقيقي.

### 2. جدول `AgentPrompts` (إدارة عقول الوكلاء)

للاحتفاظ بالبرومبتات وتحديثها بدون الحاجة لعمل Deploy للكود.

- **Id**: UUID
- **AgentName**: اسم الوكيل (مثال: `01_Intent_Classifier`)
- **PromptVersion**: رقم الإصدار (مثال: `v1.2`)
- **SystemPrompt**: (Text) نص البرومبت الأساسي.
- **ConfigurationJson**: (JSON) إعدادات الموديل (Temperature, MaxTokens).
- **IsProduction**: Boolean (هل هذا هو البرومبت الشغال حالياً؟).

### 3. جدول `AiSessions` (الذاكرة قصيرة المدى - Shared Context)

هذا هو المكان الذي تتواصل فيه الـ 7 Agents مع بعضها البعض أثناء معالجة طلب المستخدم.

- **SessionId**: UUID
- **UserId**: UUID (صاحب الطلب من الـ ERP)
- **TenantId**: UUID
- **OriginalSpeech**: (Text) "سلفت محمد 5000..."
- **CurrentStatus**: (String) مثال: `AWAITING_USER_CONFIRMATION` أو `COMPLETED`
- **SharedContextJson**: (JSON) الكائن الذي يتم تمريره بين الوكلاء ويحتوي على النوايا، الكيانات، والمسودات.
- **CreatedAt**: Timestamp
- **ExpiresAt**: Timestamp (لمسح الجلسات المعلقة بعد فترة).

### 4. جدول `ExecutionLogs` (سجل التعلم والتحليل)

لمعرفة أداء الذكاء الاصطناعي وتحسينه (أو تفعيل الـ Auto-Healer).

- **Id**: UUID
- **SessionId**: UUID
- **GeneratedSql**: (Text) الـ SQL الذي كتبه الـ AI.
- **ExecutionStatus**: `SUCCESS`, `DB_ERROR`, `AI_HALLUCINATION`
- **ErrorMessage**: إن وجد.
- **AutoHealed**: Boolean (هل تم تصحيح الخطأ تلقائياً؟).
- **CreatedAt**: Timestamp.

### 5. جدول `KnowledgeBase` (الذاكرة طويلة المدى - RAG)

_(يتطلب pgvector)_
يحتوي على قواعد اللغة العربية، الأخطاء الشائعة، وطرق حلها.

- **Id**: UUID
- **Topic**: (String) مثال: "Arabic_Quantities"
- **Content**: (Text) الشرح (مثال: "نص كرتونة تعني 12 زجاجة").
- **Embedding**: (Vector) للبحث الدلالي المتقدم.

---

## 🔄 دورة حياة البيانات (كيف يعمل العقل)

1. **مرحلة الاستيقاظ (Sync):**
   يوجد سكريبت يعمل مرة يومياً، يقرأ هيكل الـ ERP الأساسي (Tables, Columns) ويقوم بتحديث جدول `DatabaseSchemas` في عقل الـ WISC.
2. **مرحلة التفكير (Session):**
   عندما يتحدث المستخدم، يتم إنشاء سجل في `AiSessions`. كل Agent يقوم بقراءة الـ `SharedContextJson`، يضيف عليه الجزء الخاص به، ويقوم بعمل Update لنفس السجل.
3. **مرحلة التنفيذ:**
   يتم حفظ الـ SQL النهائي المولد في `ExecutionLogs`. إذا نجح، يتم تنفيذه في الـ ERP الحقيقي.
