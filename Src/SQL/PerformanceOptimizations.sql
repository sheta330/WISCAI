-- =============================================
-- WISC Performance Audit - SQL Improvements
-- تحسينات فورية للأداء
-- =============================================

-- 🚨 CRITICAL: Missing Indexes causing >100ms queries
-- =============================================

-- 1. Add composite index for tenant isolation + date filtering
CREATE INDEX IF NOT EXISTS idx_ledger_transactions_performance 
ON LedgerTransactions (TenantId, TransactionDate DESC, ContactId)
INCLUDE (GrandTotal, TransactionType, PaymentStatus);

-- 2. Add index for contact lookups (common in AI queries)
CREATE INDEX IF NOT EXISTS idx_contacts_tenant_name 
ON Contacts (TenantId, Name);

-- 3. Add index for product lookups
CREATE INDEX IF NOT EXISTS idx_products_tenant_name 
ON Products (TenantId, ProductName);

-- 4. Add GIN index for text search (Semantic Search)
CREATE INDEX IF NOT EXISTS idx_contacts_name_gin 
ON Contacts USING gin(to_tsvector('simple', Name));

-- 5. Add index for join optimization
CREATE INDEX IF NOT EXISTS idx_transaction_items_lookup 
ON LedgerTransactionItems (TransactionId, ProductId)
INCLUDE (Quantity, UnitPrice, LineTotal);

-- =============================================
-- 🛠️ IMMEDIATE FIXES - SmartSyncEngine Optimization
-- =============================================

-- Add UpdatedAt trigger for automatic timestamp updates
CREATE OR REPLACE FUNCTION update_updated_at_column()
RETURNS TRIGGER AS $$
BEGIN
    NEW.UpdatedAt = NOW();
    RETURN NEW;
END;
$$ language 'plpgsql';

-- Apply to all entity tables
CREATE TRIGGER update_databasetables_updated_at BEFORE UPDATE ON DatabaseTables 
FOR EACH ROW EXECUTE FUNCTION update_updated_at_column();

CREATE TRIGGER update_tablecolumns_updated_at BEFORE UPDATE ON TableColumns 
FOR EACH ROW EXECUTE FUNCTION update_updated_at_column();

-- =============================================
-- 📊 Partitioning Strategy for Large Tables
-- =============================================

-- Partition ExecutionLogs by month for faster querying
CREATE TABLE IF NOT EXISTS ExecutionLogs_Partitioned (
    LIKE ExecutionLogs INCLUDING ALL
) PARTITION BY RANGE (CreatedAt);

-- Create monthly partitions
CREATE TABLE ExecutionLogs_2025_04 PARTITION OF ExecutionLogs_Partitioned
    FOR VALUES FROM ('2025-04-01') TO ('2025-05-01');

CREATE TABLE ExecutionLogs_2025_05 PARTITION OF ExecutionLogs_Partitioned
    FOR VALUES FROM ('2025-05-01') TO ('2025-06-01');

-- =============================================
-- 🚀 Connection Pooling & Performance Settings
-- =============================================

-- Optimize PostgreSQL for AI workload
ALTER SYSTEM SET max_connections = '200';
ALTER SYSTEM SET shared_buffers = '256MB';
ALTER SYSTEM SET effective_cache_size = '768MB';
ALTER SYSTEM SET work_mem = '16MB';
ALTER SYSTEM SET maintenance_work_mem = '64MB';

-- For high-volume sync operations
ALTER SYSTEM SET wal_buffers = '16MB';
ALTER SYSTEM SET checkpoint_completion_target = '0.9';
ALTER SYSTEM SET random_page_cost = '1.1'; -- For SSD storage

