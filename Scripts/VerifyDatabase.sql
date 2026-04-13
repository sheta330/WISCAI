-- =============================================
-- WISC Mind Database Verification Script
-- =============================================
-- Run this in PostgreSQL to verify the EF Core migration was applied correctly

-- 1. List all tables in the public schema
SELECT table_name AS "Table Name"
FROM information_schema.tables
WHERE table_schema = 'public'
ORDER BY table_name;

-- 2. Verify DatabasesRegistry table structure
SELECT column_name, data_type, is_nullable, column_default
FROM information_schema.columns
WHERE table_name = 'DatabasesRegistry'
ORDER BY ordinal_position;

-- 3. Check __EFMigrationsHistory table (EF Core tracking)
SELECT migration_id, applied_on
FROM "__EFMigrationsHistory"
ORDER BY applied_on DESC;

-- 4. Count tables created
SELECT COUNT(*) AS "Total Tables" 
FROM information_schema.tables
WHERE table_schema = 'public';

-- 5. Verify key tables exist (DatabasesRegistry is critical)
SELECT 
    CASE WHEN EXISTS (
        SELECT 1 FROM information_schema.tables 
        WHERE table_name = 'DatabasesRegistry'
    ) THEN '✅ DatabasesRegistry exists'
    ELSE '❌ DatabasesRegistry MISSING'
    END AS status;
