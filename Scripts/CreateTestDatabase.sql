-- ============================================
-- WISC ERP Test Database Setup Script
-- SQL Server
-- ============================================

-- 1. إنشاء الداتا بيز
IF NOT EXISTS (SELECT * FROM sys.databases WHERE name = 'WISC_ERP_Test')
BEGIN
    CREATE DATABASE WISC_ERP_Test;
END
GO

USE WISC_ERP_Test;
GO

-- 2. جدول جهات الاتصال
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Contacts')
BEGIN
    CREATE TABLE Contacts (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        Name NVARCHAR(200) NOT NULL,
        Phone NVARCHAR(50),
        Email NVARCHAR(200),
        Balance DECIMAL(18,2) DEFAULT 0,
        Type NVARCHAR(50), -- 'Customer', 'Supplier', 'Both'
        CreatedAt DATETIME2 DEFAULT GETDATE(),
        TenantId UNIQUEIDENTIFIER DEFAULT NEWID()
    );

    -- إضافة بيانات تجريبية
    INSERT INTO Contacts (Id, Name, Phone, Balance, Type) VALUES
    (NEWID(), N'محمد أحمد', '01012345678', 3500.00, 'Customer'),
    (NEWID(), N'علي حسن', '01112345679', -1200.00, 'Supplier'),
    (NEWID(), N'خالد محمود', '01212345680', 8000.00, 'Both'),
    (NEWID(), N'أحمد سعيد', '01512345681', 0.00, 'Customer'),
    (NEWID(), N'سعيد محمد', '01012345682', -5000.00, 'Supplier');
END
GO

-- 3. جدول الحركات المالية
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'LedgerTransactions')
BEGIN
    CREATE TABLE LedgerTransactions (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        ContactId UNIQUEIDENTIFIER NOT NULL,
        TransactionType NVARCHAR(50), -- 'LOAN', 'PAYMENT', 'SALE', 'PURCHASE'
        GrandTotal DECIMAL(18,2) NOT NULL,
        TransactionDate DATETIME2 DEFAULT GETDATE(),
        Notes NVARCHAR(1000),
        Status NVARCHAR(50) DEFAULT 'Active',
        TenantId UNIQUEIDENTIFIER DEFAULT NEWID(),
        FOREIGN KEY (ContactId) REFERENCES Contacts(Id)
    );

    -- إضافة حركات تجريبية
    DECLARE @Contact1 UNIQUEIDENTIFIER = (SELECT TOP 1 Id FROM Contacts WHERE Name = N'محمد أحمد');
    DECLARE @Contact2 UNIQUEIDENTIFIER = (SELECT TOP 1 Id FROM Contacts WHERE Name = N'علي حسن');
    DECLARE @Contact3 UNIQUEIDENTIFIER = (SELECT TOP 1 Id FROM Contacts WHERE Name = N'خالد محمود');

    INSERT INTO LedgerTransactions (ContactId, TransactionType, GrandTotal, Notes) VALUES
    (@Contact1, 'LOAN', 5000.00, N'سلفة لمحمد'),
    (@Contact1, 'PAYMENT', 1500.00, N'سداد جزئي'),
    (@Contact2, 'PURCHASE', 2500.00, N'شراء بضاعة من علي'),
    (@Contact3, 'LOAN', 8000.00, N'سلفة كبيرة'),
    (@Contact1, 'LOAN', 2000.00, N'سلفة تانية');
END
GO

-- 4. جدول المنتجات
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Products')
BEGIN
    CREATE TABLE Products (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        Name NVARCHAR(200) NOT NULL,
        StockQuantity DECIMAL(18,2) DEFAULT 0,
        UnitPrice DECIMAL(18,2) DEFAULT 0,
        Category NVARCHAR(100),
        CreatedAt DATETIME2 DEFAULT GETDATE()
    );

    INSERT INTO Products (Id, Name, StockQuantity, UnitPrice, Category) VALUES
    (NEWID(), N'بيبسي 330ml', 150, 25.00, N'مشروبات'),
    (NEWID(), N'كوكاكولا 330ml', 200, 25.00, N'مشروبات'),
    (NEWID(), N'مياه معدنية 500ml', 300, 10.00, N'مشروبات'),
    (NEWID(), N'عصير برتقال', 50, 35.00, N'مشروبات'),
    (NEWID(), N'كراتين فارغة', 100, 5.00, N'تغليف');
END
GO

-- 5. جدول بنود الفاتورة
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'LedgerTransactionItems')
BEGIN
    CREATE TABLE LedgerTransactionItems (
        Id UNIQUEIDENTIFIER PRIMARY KEY DEFAULT NEWID(),
        TransactionId UNIQUEIDENTIFIER NOT NULL,
        ProductId UNIQUEIDENTIFIER,
        Quantity DECIMAL(18,2) NOT NULL,
        UnitPrice DECIMAL(18,2) NOT NULL,
        Total DECIMAL(18,2) NOT NULL,
        FOREIGN KEY (TransactionId) REFERENCES LedgerTransactions(Id),
        FOREIGN KEY (ProductId) REFERENCES Products(Id)
    );

    -- إضافة بنود
    DECLARE @Trans1 UNIQUEIDENTIFIER = (SELECT TOP 1 Id FROM LedgerTransactions WHERE GrandTotal = 2500);
    DECLARE @Product1 UNIQUEIDENTIFIER = (SELECT TOP 1 Id FROM Products WHERE Name = N'بيبسي 330ml');

    IF @Trans1 IS NOT NULL AND @Product1 IS NOT NULL
    BEGIN
        INSERT INTO LedgerTransactionItems (TransactionId, ProductId, Quantity, UnitPrice, Total) VALUES
        (@Trans1, @Product1, 100, 25.00, 2500.00);
    END
END
GO

-- 6. إضافة Descriptions للجداول والأعمدة (للـ Schema Reader)
EXEC sp_addextendedproperty 
    @name = N'MS_Description', 
    @value = N'جدول جهات الاتصال (عملاء وموردين)',
    @level0type = N'SCHEMA', @level0name = 'dbo',
    @level1type = N'TABLE',  @level1name = 'Contacts';

EXEC sp_addextendedproperty 
    @name = N'MS_Description', 
    @value = N'جدول الحركات المالية (سلف - فواتير - سندات)',
    @level0type = N'SCHEMA', @level0name = 'dbo',
    @level1type = N'TABLE',  @level1name = 'LedgerTransactions';

EXEC sp_addextendedproperty 
    @name = N'MS_Description', 
    @value = N'جدول المنتجات والمخزون',
    @level0type = N'SCHEMA', @level0name = 'dbo',
    @level1type = N'TABLE',  @level1name = 'Products';

EXEC sp_addextendedproperty 
    @name = N'MS_Description', 
    @value = N'بنود الفواتير والحركات',
    @level0type = N'SCHEMA', @level0name = 'dbo',
    @level1type = N'TABLE',  @level1name = 'LedgerTransactionItems';

PRINT '✅ WISC_ERP_Test database created successfully!';
PRINT '📝 Tables: Contacts, LedgerTransactions, Products, LedgerTransactionItems';
PRINT '💾 Sample data inserted';
