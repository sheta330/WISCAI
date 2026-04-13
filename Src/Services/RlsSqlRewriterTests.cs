using System;
using System.Collections.Generic;
using Wisc.Mind.Models;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// CRIT-1: RLS SQL Rewriter - Test Samples
    /// Demonstrates Before/After SQL transformation
    /// </summary>
    public static class RlsSqlRewriterTests
    {
        /// <summary>
        /// Test Sample 1: Simple DELETE
        /// BEFORE: DELETE FROM Invoices WHERE Id = 5
        /// AFTER:  DELETE FROM Invoices WHERE Id = 5 AND TenantId = 'guid'
        /// </summary>
        public static void TestSimpleDelete()
        {
            Console.WriteLine("=== TEST 1: Simple DELETE ===");
            
            var policies = new List<RowSecurityPolicy>
            {
                new RowSecurityPolicy
                {
                    TableName = "Invoices",
                    RlsColumnName = "TenantId",
                    TableType = RlsTableType.TenantScoped,
                    IsEnabled = true
                }
            };
            
            var tenantId = Guid.Parse("550e8400-e29b-41d4-a716-446655440000");
            var rewriter = new RlsSqlRewriter(policies, tenantId);
            
            string originalSql = "DELETE FROM Invoices WHERE Id = 5";
            
            Console.WriteLine("BEFORE:");
            Console.WriteLine(originalSql);
            Console.WriteLine();
            
            var result = rewriter.RewriteSql(originalSql);
            
            Console.WriteLine("AFTER:");
            Console.WriteLine(result.ModifiedSql);
            Console.WriteLine();
            Console.WriteLine($"RLS Applied: {result.RlsApplied}");
            Console.WriteLine($"Protected Tables: {string.Join(", ", result.ProtectedTables)}");
            Console.WriteLine();
            
            // Expected Output:
            // AFTER:
            // DELETE FROM Invoices WHERE Id = 5 AND TenantId = '550e8400-e29b-41d4-a716-446655440000'
        }
        
        /// <summary>
        /// Test Sample 2: Complex UPDATE with JOIN
        /// BEFORE: UPDATE u SET u.Name = 'John' FROM Users u JOIN Departments d ON u.DeptId = d.Id WHERE d.Name = 'IT'
        /// AFTER:  UPDATE u SET u.Name = 'John' FROM Users u JOIN Departments d ON u.DeptId = d.Id WHERE d.Name = 'IT' AND u.TenantId = 'guid'
        /// </summary>
        public static void TestComplexUpdateWithJoin()
        {
            Console.WriteLine("=== TEST 2: Complex UPDATE with JOIN ===");
            
            var policies = new List<RowSecurityPolicy>
            {
                new RowSecurityPolicy
                {
                    TableName = "Users",
                    RlsColumnName = "TenantId",
                    TableType = RlsTableType.TenantScoped,
                    IsEnabled = true
                },
                new RowSecurityPolicy
                {
                    TableName = "Departments",
                    RlsColumnName = "TenantId", 
                    TableType = RlsTableType.SharedReference, // Note: SharedReference - no RLS!
                    IsEnabled = true
                }
            };
            
            var tenantId = Guid.Parse("550e8400-e29b-41d4-a716-446655440000");
            var rewriter = new RlsSqlRewriter(policies, tenantId);
            
            string originalSql = @"
                UPDATE u 
                SET u.Name = 'John' 
                FROM Users u 
                JOIN Departments d ON u.DeptId = d.Id 
                WHERE d.Name = 'IT'";
            
            Console.WriteLine("BEFORE:");
            Console.WriteLine(originalSql.Trim());
            Console.WriteLine();
            
            var result = rewriter.RewriteSql(originalSql);
            
            Console.WriteLine("AFTER:");
            Console.WriteLine(result.ModifiedSql);
            Console.WriteLine();
            Console.WriteLine($"RLS Applied: {result.RlsApplied}");
            Console.WriteLine($"Protected Tables: {string.Join(", ", result.ProtectedTables)}");
            Console.WriteLine($"Warnings: {string.Join(", ", result.Warnings)}");
            Console.WriteLine();
            
            // Expected Output:
            // AFTER:
            // UPDATE u SET u.Name = 'John' FROM Users u JOIN Departments d ON u.DeptId = d.Id WHERE d.Name = 'IT' AND TenantId = '550e8400-e29b-41d4-a716-446655440000'
            //
            // RLS Applied: True
            // Protected Tables: Users
            // Note: Departments is SharedReference, so no RLS applied there
        }
        
        /// <summary>
        /// Test Sample 3: SELECT with multiple JOINs
        /// BEFORE: SELECT o.*, c.Name FROM Orders o JOIN Customers c ON o.CustomerId = c.Id JOIN Products p ON o.ProductId = p.Id WHERE p.Price > 100
        /// AFTER:  SELECT o.*, c.Name FROM Orders o JOIN Customers c ON o.CustomerId = c.Id JOIN Products p ON o.ProductId = p.Id WHERE p.Price > 100 AND o.TenantId = 'guid' AND c.TenantId = 'guid'
        /// </summary>
        public static void TestSelectWithMultipleJoins()
        {
            Console.WriteLine("=== TEST 3: SELECT with Multiple JOINs ===");
            
            var policies = new List<RowSecurityPolicy>
            {
                new RowSecurityPolicy
                {
                    TableName = "Orders",
                    RlsColumnName = "TenantId",
                    TableType = RlsTableType.TenantScoped,
                    IsEnabled = true
                },
                new RowSecurityPolicy
                {
                    TableName = "Customers",
                    RlsColumnName = "TenantId",
                    TableType = RlsTableType.TenantScoped,
                    IsEnabled = true
                },
                new RowSecurityPolicy
                {
                    TableName = "Products",
                    RlsColumnName = "TenantId",
                    TableType = RlsTableType.SharedReference, // Shared catalog
                    IsEnabled = true
                }
            };
            
            var tenantId = Guid.Parse("550e8400-e29b-41d4-a716-446655440000");
            var rewriter = new RlsSqlRewriter(policies, tenantId);
            
            string originalSql = @"
                SELECT o.*, c.Name, p.ProductName 
                FROM Orders o 
                JOIN Customers c ON o.CustomerId = c.Id 
                JOIN Products p ON o.ProductId = p.Id 
                WHERE p.Price > 100";
            
            Console.WriteLine("BEFORE:");
            Console.WriteLine(originalSql.Trim());
            Console.WriteLine();
            
            var result = rewriter.RewriteSql(originalSql);
            
            Console.WriteLine("AFTER:");
            Console.WriteLine(result.ModifiedSql);
            Console.WriteLine();
            Console.WriteLine($"RLS Applied: {result.RlsApplied}");
            Console.WriteLine($"Protected Tables: {string.Join(", ", result.ProtectedTables)}");
            Console.WriteLine();
            
            // Expected Output:
            // AFTER:
            // SELECT o.*, c.Name, p.ProductName FROM Orders o JOIN Customers c ON o.CustomerId = c.Id JOIN Products p ON o.ProductId = p.Id WHERE p.Price > 100 AND TenantId = '550e8400-e29b-41d4-a716-446655440000'
            //
            // RLS Applied: True
            // Protected Tables: Orders, Customers
            // Note: Products is SharedReference, so no RLS
        }
        
        /// <summary>
        /// Test Sample 4: INSERT (Warning - no WHERE clause to inject)
        /// BEFORE: INSERT INTO Invoices (CustomerId, Amount) VALUES (1, 100.00)
        /// AFTER:  INSERT INTO Invoices (CustomerId, Amount) VALUES (1, 100.00)
        ///         + Warning: "RLS table 'Invoices' in INSERT - ensure TenantId is set in VALUES clause"
        /// </summary>
        public static void TestInsert()
        {
            Console.WriteLine("=== TEST 4: INSERT (No WHERE clause) ===");
            
            var policies = new List<RowSecurityPolicy>
            {
                new RowSecurityPolicy
                {
                    TableName = "Invoices",
                    RlsColumnName = "TenantId",
                    TableType = RlsTableType.TenantScoped,
                    IsEnabled = true
                }
            };
            
            var tenantId = Guid.Parse("550e8400-e29b-41d4-a716-446655440000");
            var rewriter = new RlsSqlRewriter(policies, tenantId);
            
            string originalSql = "INSERT INTO Invoices (CustomerId, Amount) VALUES (1, 100.00)";
            
            Console.WriteLine("BEFORE:");
            Console.WriteLine(originalSql);
            Console.WriteLine();
            
            var result = rewriter.RewriteSql(originalSql);
            
            Console.WriteLine("AFTER:");
            Console.WriteLine(result.ModifiedSql);
            Console.WriteLine();
            Console.WriteLine($"RLS Applied: {result.RlsApplied}");
            Console.WriteLine($"Warnings: {string.Join(", ", result.Warnings)}");
            Console.WriteLine();
            
            // Expected Output:
            // AFTER:
            // INSERT INTO Invoices (CustomerId, Amount) VALUES (1, 100.00)
            //
            // RLS Applied: True
            // Protected Tables: Invoices
            // Warnings: RLS table 'Invoices' in INSERT - ensure TenantId is set in VALUES clause
        }
        
        /// <summary>
        /// Test Sample 5: No RLS Policy (Shared Reference Table)
        /// BEFORE: SELECT * FROM Countries WHERE Code = 'US'
        /// AFTER:  SELECT * FROM Countries WHERE Code = 'US'
        ///         (No RLS applied - SharedReference table type)
        /// </summary>
        public static void TestNoRlsPolicy()
        {
            Console.WriteLine("=== TEST 5: Shared Reference Table (No RLS) ===");
            
            var policies = new List<RowSecurityPolicy>
            {
                new RowSecurityPolicy
                {
                    TableName = "Countries",
                    RlsColumnName = "TenantId",
                    TableType = RlsTableType.SharedReference, // NO RLS!
                    IsEnabled = true
                }
            };
            
            var tenantId = Guid.Parse("550e8400-e29b-41d4-a716-446655440000");
            var rewriter = new RlsSqlRewriter(policies, tenantId);
            
            string originalSql = "SELECT * FROM Countries WHERE Code = 'US'";
            
            Console.WriteLine("BEFORE:");
            Console.WriteLine(originalSql);
            Console.WriteLine();
            
            var result = rewriter.RewriteSql(originalSql);
            
            Console.WriteLine("AFTER:");
            Console.WriteLine(result.ModifiedSql);
            Console.WriteLine();
            Console.WriteLine($"RLS Applied: {result.RlsApplied}");
            Console.WriteLine($"Protected Tables: {(result.ProtectedTables.Any() ? string.Join(", ", result.ProtectedTables) : "None")}");
            Console.WriteLine();
            
            // Expected Output:
            // AFTER:
            // SELECT * FROM Countries WHERE Code = 'US'
            //
            // RLS Applied: False
            // Protected Tables: None
        }
        
        /// <summary>
        /// Run all test samples
        /// </summary>
        public static void RunAllTests()
        {
            Console.WriteLine("╔════════════════════════════════════════════════════════════╗");
            Console.WriteLine("║  CRIT-1: RLS SQL Rewriter - Test Samples                  ║");
            Console.WriteLine("╚════════════════════════════════════════════════════════════╝");
            Console.WriteLine();
            
            TestSimpleDelete();
            TestComplexUpdateWithJoin();
            TestSelectWithMultipleJoins();
            TestInsert();
            TestNoRlsPolicy();
            
            Console.WriteLine("╔════════════════════════════════════════════════════════════╗");
            Console.WriteLine("║  All tests completed!                                       ║");
            Console.WriteLine("╚════════════════════════════════════════════════════════════╝");
        }
    }
}
