-- Verify database schema - run with psql or pgAdmin
-- Connection: host=localhost, port=1999, db=WISC_Mined_FULL, user=postgres

-- 1. List all tables (case-sensitive check)
SELECT 
    schemaname,
    tablename,
    CASE 
        WHEN tablename = 'DatabasesRegistry' THEN 'Exact match'
        WHEN LOWER(tablename) = 'databasesregistry' THEN 'Lowercase match'
        ELSE 'Other'
    END as match_status
FROM pg_tables
WHERE schemaname = 'public'
ORDER BY tablename;

-- 2. Check if exact-case table exists
SELECT EXISTS (
    SELECT 1 FROM pg_tables 
    WHERE schemaname = 'public' 
    AND tablename = 'DatabasesRegistry'
) as exact_case_exists;

-- 3. Try to select from DatabasesRegistry (quoted = case-sensitive)
-- This is what EF Core generates
-- If this fails, the table wasn't created properly
