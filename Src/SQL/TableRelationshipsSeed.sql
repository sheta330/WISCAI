-- =============================================
-- WISC Table Relationships - ERP Schema Optimization
-- اقتراحات تحسين علاقات الجداول للـ Join المثالي
-- =============================================

-- =============================================
-- CORE ERP RELATIONSHIPS (العلاقات الأساسية)
-- =============================================

-- 1. LedgerTransactions ↔ Contacts (العملاء/الموردين)
INSERT INTO TableRelationships (Id, SourceTableId, TargetTableId, JoinCondition, IsOptimizedPath)
VALUES (
    gen_random_uuid(),
    'ledger_transactions_table_uuid',
    'contacts_table_uuid',
    'LedgerTransactions.ContactId = Contacts.Id AND LedgerTransactions.TenantId = Contacts.TenantId',
    true
);

-- 2. LedgerTransactions ↔ Branches (الفروع)
INSERT INTO TableRelationships (Id, SourceTableId, TargetTableId, JoinCondition, IsOptimizedPath)
VALUES (
    gen_random_uuid(),
    'ledger_transactions_table_uuid',
    'branches_table_uuid',
    'LedgerTransactions.BranchId = Branches.Id',
    true
);

-- 3. LedgerTransactionItems ↔ Products (المنتجات)
INSERT INTO TableRelationships (Id, SourceTableId, TargetTableId, JoinCondition, IsOptimizedPath)
VALUES (
    gen_random_uuid(),
    'ledger_transaction_items_table_uuid',
    'products_table_uuid',
    'LedgerTransactionItems.ProductId = Products.Id',
    true
);

-- 4. LedgerTransactionItems ↔ LedgerTransactions (الأبناء للآباء)
INSERT INTO TableRelationships (Id, SourceTableId, TargetTableId, JoinCondition, IsOptimizedPath)
VALUES (
    gen_random_uuid(),
    'ledger_transaction_items_table_uuid',
    'ledger_transactions_table_uuid',
    'LedgerTransactionItems.TransactionId = LedgerTransactions.Id',
    true
);

-- =============================================
-- INVENTORY RELATIONSHIPS (علاقات المخزون)
-- =============================================

-- 5. InventoryBalances ↔ Products
INSERT INTO TableRelationships (Id, SourceTableId, TargetTableId, JoinCondition, IsOptimizedPath)
VALUES (
    gen_random_uuid(),
    'inventory_balances_table_uuid',
    'products_table_uuid',
    'InventoryBalances.ProductId = Products.Id',
    true
);

-- 6. InventoryBalances ↔ Warehouses (المخازن)
INSERT INTO TableRelationships (Id, SourceTableId, TargetTableId, JoinCondition, IsOptimizedPath)
VALUES (
    gen_random_uuid(),
    'inventory_balances_table_uuid',
    'warehouses_table_uuid',
    'InventoryBalances.WarehouseId = Warehouses.Id',
    true
);

-- =============================================
-- FINANCIAL RELATIONSHIPS (علاقات مالية)
-- =============================================

-- 7. LoanAccounts ↔ Contacts (حسابات السلف)
INSERT INTO TableRelationships (Id, SourceTableId, TargetTableId, JoinCondition, IsOptimizedPath)
VALUES (
    gen_random_uuid(),
    'loan_accounts_table_uuid',
    'contacts_table_uuid',
    'LoanAccounts.ContactId = Contacts.Id AND LoanAccounts.TenantId = Contacts.TenantId',
    true
);

-- 8. LoanInstallments ↔ LoanAccounts (أقساط السلف)
INSERT INTO TableRelationships (Id, SourceTableId, TargetTableId, JoinCondition, IsOptimizedPath)
VALUES (
    gen_random_uuid(),
    'loan_installments_table_uuid',
    'loan_accounts_table_uuid',
    'LoanInstallments.LoanAccountId = LoanAccounts.Id',
    true
);

-- 9. Payments ↔ LedgerTransactions (المدفوعات)
INSERT INTO TableRelationships (Id, SourceTableId, TargetTableId, JoinCondition, IsOptimizedPath)
VALUES (
    gen_random_uuid(),
    'payments_table_uuid',
    'ledger_transactions_table_uuid',
    'Payments.TransactionId = LedgerTransactions.Id',
    true
);

-- =============================================
-- COMPOSITE INDEXES FOR PERFORMANCE (فهارس مركبة)
-- =============================================

-- Index 1: Tenant + Date (اكثر استخداما في التقارير)
CREATE INDEX IF NOT EXISTS idx_transactions_tenant_date 
ON LedgerTransactions (TenantId, TransactionDate DESC);

-- Index 2: Contact + Type (للبحث عن معاملات عميل)
CREATE INDEX IF NOT EXISTS idx_transactions_contact_type 
ON LedgerTransactions (ContactId, TransactionType);

-- Index 3: Product + Warehouse (للمخزون)
CREATE INDEX IF NOT EXISTS idx_inventory_product_warehouse 
ON InventoryBalances (ProductId, WarehouseId);

-- Index 4: Loan + Status (للسلف المستحقة)
CREATE INDEX IF NOT EXISTS idx_loans_status_duedate 
ON LoanAccounts (Status, NextDueDate) 
WHERE Status = 'ACTIVE';
