-- =============================================
-- WISC Semantic Search Index - Egyptian & Franco Arabic Keywords
-- توسيع الدلالة اللغوية للهجة المصرية والفرانكو
-- =============================================

-- =============================================
-- 1. TRANSACTION TYPES (أنواع المعاملات)
-- =============================================

-- LOAN / سلفة
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'loan_table_uuid', 'سلفة سلف قرض دين اديته', 
'[ "سلف", "سلفت", "سلفة", "قرض", "دين", "اديته", "اديت", "lent", "loan", "borrowed", "دين عليه", "عليه فلوس" ]');

-- SALE / بيع
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'sale_table_uuid', 'بيع بعت باع حولتله', 
'[ "بعت", "بيع", "باع", "حولتله", "حولت", "sold", "sale", "selling", "باعه", "اشتري مني" ]');

-- PURCHASE / شراء
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'purchase_table_uuid', 'شراء اشتريت جبت', 
'[ "اشتريت", "جبت", "جبت منه", "شراء", "اشترى", "purchased", "bought", "اشتري", "جايب منه" ]');

-- =============================================
-- 2. FINANCIAL TERMS (مصطلحات مالية مصرية)
-- =============================================

-- CASH / كاش
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'payment_method_column', 'كاش نقدي فلوس كاش', 
'[ "كاش", "كاشه", "فلوس", "نقدي", "نقده", "cash", "فلوسه", "فلوس على", "كاش على" ]');

-- CREDIT / آجل
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'payment_method_column', 'آجل دفعة تقسيط', 
'[ "آجل", "اجل", "دفعة", "تقسيط", "قسط", "credit", "آجل عليه", "آجله", "هيدفع بعدين" ]');

-- NETTING / تسوية
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'netting_column', 'تسوية صافي خصم', 
'[ "تسوية", "صافي", "خصم", "نقاص", "netted", " netting", "سلفة على الفاتورة", "اقص من السلفة" ]');

-- =============================================
-- 3. COMMON EGYPTIAN/FRANCO TERMS
-- =============================================

-- INVOICE / فاتورة (Franco: Fatura, Nota)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'invoice_table_uuid', 'فاتورة نوتة فواتير', 
'[ "فاتورة", "فاتوره", "فواتير", "نوتة", "نوته", "nota", "fatura", "فواتيره", "فاتورته" ]');

-- RECEIPT / سند
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'invoice_table_uuid', 'سند سند قبض', 
'[ "سند", "سند قبض", "ايصال", "يصال", "receipt", "sanad", "قبض", "قبضته", "اخد الفلوس" ]');

-- CHECK / شيك (Franco: Shekk)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'payment_method_column', 'شيك شيكك شيكات', 
'[ "شيك", "شيكك", "شيكات", "shekk", "check", "cheque", "شيكاته", "شيك ل", "شيك على" ]');

-- TRANSFER / تحويل (Franco: Tehweel)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'transfer_table_uuid', 'تحويل حولت', 
'[ "تحويل", "حولت", "حولتله", "حولته", "tehweel", "transfer", "transfered", "حولت الفلوس", "حولت له" ]');

-- =============================================
-- 4. UNITS & MEASUREMENTS (وحدات القياس المصرية)
-- =============================================

-- CARTON / كرتونة (Franco: Kartona)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'quantity_column', 'كرتونة كراتين كرتونه', 
'[ "كرتونة", "كراتين", "كرتونه", "kartona", "carton", "كرتونه", "كرتونا", "كراتينه" ]');

-- BAG / شيكارة (Franco: Shikara)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'quantity_column', 'شيكارة شكاير شكارة', 
'[ "شيكارة", "شكاير", "شكارة", "shikara", "bag", "شيكاره", "شكاره", "شيكاير" ]');

-- PIECE / قطعة (Franco: Ta3a)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'quantity_column', 'قطعة قطع حبة', 
'[ "قطعة", "قطع", "حبة", "حبه", "ta3a", "piece", "qeta3", "قطعه", "حبات" ]');

-- BOX / علبة (Franco: 3alba)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'quantity_column', 'علبة علب 3alba', 
'[ "علبة", "علب", "3alba", "3alb", "box", "can", "علبه", "علبته", "علبته" ]');

-- DOZEN / درزن
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'quantity_column', 'درزن درزنه', 
'[ "درزن", "درزنه", "dozens", "dozen", "درزنات", "درزن كامل" ]');

-- =============================================
-- 5. PEOPLE & RELATIONSHIPS (العملاء والموردين)
-- =============================================

-- CUSTOMER / عميل
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'customers_table_uuid', 'عميل زبون', 
'[ "عميل", "زبون", "customer", "client", "عميلي", "زبوني", "زباين", "عملايا" ]');

-- SUPPLIER / مورد
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'suppliers_table_uuid', 'مورد جبت منه', 
'[ "مورد", "موردين", "supplier", "vendor", "جبت منه", "جيب منه", "المورد", "موردنا" ]');

-- CONTACT / طرف (Franco: Taraf)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'contacts_table_uuid', 'طرف اشخاص شخص', 
'[ "طرف", "طرفين", "ashkhas", "taraf", "contact", "person", "شخص", "اشخاص" ]');

-- =============================================
-- 6. COMMON BUSINESS VERBS (أفعال تجارية)
-- =============================================

-- PAID / دفعت (Franco: Dafa3t)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'payment_status_column', 'دفعت دافع سددت', 
'[ "دفعت", "دافع", "سددت", "دفع", "dafa3t", "paid", "دفعته", "سددته", "دفعتله" ]');

-- RECEIVED / استلمت (Franco: Estalamt)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'delivery_status_column', 'استلمت وصل', 
'[ "استلمت", "وصل", "وصلني", "سلم", "estalamt", "received", "اخدت", "استلام" ]');

-- DELIVERED / سلمت (Franco: Sallamt)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'delivery_status_column', 'سلمت وصلت', 
'[ "سلمت", "وصلت", "وصلتله", "sallamt", "delivered", "وصلتها", "وصلته" ]');

-- RETURNED / مرتجع
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'transaction_type_column', 'مرتجع رجعت', 
'[ "مرتجع", "رجعت", "return", "returned", "رجع", "رجعتله", "راجع", "مرتجعات" ]');

-- DISCOUNT / خصم (Franco: Khasm)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'discount_column', 'خصم خصمت', 
'[ "خصم", "خصمت", "khasm", "discount", "خصمتله", "خصمته", "خصم منه", "خصم تخفيض" ]');

-- BALANCE / رصيد (Franco: Raseed)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'balance_column', 'رصيد حساب', 
'[ "رصيد", "حساب", "raseed", "balance", "account", "رصيده", "حسابه", "عليه كام" ]');

-- =============================================
-- 7. EXPENSE TYPES (أنواع المصروفات)
-- =============================================

-- RENT / إيجار
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'expenses_table_uuid', 'ايجار سكن', 
'[ "ايجار", "سكن", "rent", "اجار", "ايجاره", "إيجار المحل", "ايجار المكان" ]');

-- SALARY / مرتبات
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'expenses_table_uuid', 'مرتب مرتبات', 
'[ "مرتب", "مرتبات", "salary", "mashahr", "mortab", "نقض", "نقضه", "نقض الشهر" ]');

-- UTILITIES / فواتير مرافق
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'expenses_table_uuid', 'كهربا مية غاز', 
'[ "كهربا", "مية", "غاز", "تليفون", "كهرباء", "مياه", "utilities", "bills" ]');

-- SUNDRY / خارجية (Franco: Khareg)
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'TABLE', 'expenses_table_uuid', 'خارجية مصروفات متنوعة', 
'[ "خارجية", "خارجيه", "sundry", "misc", "khareg", "مصاريف متنوعة", "متفرقات" ]');

-- =============================================
-- 8. FRANCO-ARABIC SPECIFIC
-- =============================================

-- Numbers in Franco
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'amount_column', '5,000 10,000', 
'[ "5alaf", "10talaf", "20", "100", "1000", "alf", "5alf", "10alf" ]');

-- Common Franco Phrases
INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Synonyms)
VALUES 
(gen_random_uuid(), 'COLUMN', 'notes_column', ' common phrases', 
'[ "bokra", "dilwa2ty", "men shwaya", "7alawa", "tamam", "mafish", "3ady", "kollo tamam" ]');

-- =============================================
-- Create indexes for performance
-- =============================================

CREATE INDEX IF NOT EXISTS idx_semantic_keywords ON SemanticSearchIndex USING gin(to_tsvector('simple', Keywords));
CREATE INDEX IF NOT EXISTS idx_semantic_target ON SemanticSearchIndex(TargetType, TargetId);

