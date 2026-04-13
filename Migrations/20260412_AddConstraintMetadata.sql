-- ============================================================================
-- MIGRATION: Add Constraint Metadata Columns to TableColumns
-- Date: 2026-04-12
-- Phase: 1-A - Foundation for Writes
-- ============================================================================
-- This migration adds AI DML Safety columns to the TableColumns table
-- to support constraint-aware SQL generation.
-- ============================================================================

-- ========================================
-- SQL SERVER VERSION
-- ========================================

IF EXISTS (SELECT * FROM sys.tables WHERE name = 'TableColumns')
BEGIN
    PRINT 'Migrating TableColumns table (SQL Server)...';

    -- Add IsNullable column (bit, default 1)
    IF NOT EXISTS (SELECT * FROM sys.columns 
                   WHERE Name = 'IsNullable' 
                   AND Object_ID = Object_ID(N'TableColumns'))
    BEGIN
        ALTER TABLE TableColumns 
        ADD IsNullable BIT NOT NULL DEFAULT 1;
        PRINT '✓ Added IsNullable column';
    END

    -- Add DefaultValue column (nvarchar, nullable)
    IF NOT EXISTS (SELECT * FROM sys.columns 
                   WHERE Name = 'DefaultValue' 
                   AND Object_ID = Object_ID(N'TableColumns'))
    BEGIN
        ALTER TABLE TableColumns 
        ADD DefaultValue NVARCHAR(500) NULL;
        PRINT '✓ Added DefaultValue column';
    END

    -- Add CheckConstraint column (nvarchar, nullable)
    IF NOT EXISTS (SELECT * FROM sys.columns 
                   WHERE Name = 'CheckConstraint' 
                   AND Object_ID = Object_ID(N'TableColumns'))
    BEGIN
        ALTER TABLE TableColumns 
        ADD CheckConstraint NVARCHAR(1000) NULL;
        PRINT '✓ Added CheckConstraint column';
    END

    PRINT 'SQL Server migration completed successfully.';
END
ELSE
BEGIN
    PRINT '⚠ TableColumns table not found. Skipping migration.';
END
GO

-- ========================================
-- ORACLE VERSION
-- ========================================
/*
-- Uncomment and run for Oracle databases:

DECLARE
    v_count NUMBER;
BEGIN
    DBMS_OUTPUT.PUT_LINE('Migrating TABLE_COLUMNS table (Oracle)...');

    -- Check if IsNullable column exists
    SELECT COUNT(*) INTO v_count FROM USER_TAB_COLUMNS 
    WHERE TABLE_NAME = 'TABLE_COLUMNS' AND COLUMN_NAME = 'IS_NULLABLE';
    
    IF v_count = 0 THEN
        EXECUTE IMMEDIATE 'ALTER TABLE TABLE_COLUMNS ADD (IS_NULLABLE NUMBER(1,0) DEFAULT 1)';
        DBMS_OUTPUT.PUT_LINE('✓ Added IS_NULLABLE column');
    END IF;

    -- Check if DefaultValue column exists
    SELECT COUNT(*) INTO v_count FROM USER_TAB_COLUMNS 
    WHERE TABLE_NAME = 'TABLE_COLUMNS' AND COLUMN_NAME = 'DEFAULT_VALUE';
    
    IF v_count = 0 THEN
        EXECUTE IMMEDIATE 'ALTER TABLE TABLE_COLUMNS ADD (DEFAULT_VALUE VARCHAR2(500))';
        DBMS_OUTPUT.PUT_LINE('✓ Added DEFAULT_VALUE column');
    END IF;

    -- Check if CheckConstraint column exists
    SELECT COUNT(*) INTO v_count FROM USER_TAB_COLUMNS 
    WHERE TABLE_NAME = 'TABLE_COLUMNS' AND COLUMN_NAME = 'CHECK_CONSTRAINT';
    
    IF v_count = 0 THEN
        EXECUTE IMMEDIATE 'ALTER TABLE TABLE_COLUMNS ADD (CHECK_CONSTRAINT VARCHAR2(1000))';
        DBMS_OUTPUT.PUT_LINE('✓ Added CHECK_CONSTRAINT column');
    END IF;

    DBMS_OUTPUT.PUT_LINE('Oracle migration completed successfully.');
END;
/
*/

-- ========================================
-- POST-MIGRATION VERIFICATION
-- ========================================

-- SQL Server Verification Query:
/*
SELECT 
    COLUMN_NAME,
    DATA_TYPE,
    IS_NULLABLE,
    COLUMN_DEFAULT
FROM INFORMATION_SCHEMA.COLUMNS 
WHERE TABLE_NAME = 'TableColumns'
ORDER BY ORDINAL_POSITION;
*/

-- Expected result should show:
-- - IsNullable (bit, NO, 1)
-- - DefaultValue (nvarchar, YES, NULL)
-- - CheckConstraint (nvarchar, YES, NULL)

PRINT 'Migration script completed. Run verification query to confirm.';
GO
