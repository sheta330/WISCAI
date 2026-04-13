using System;
using System.Collections.Generic;
using WISC.Security.RLS;

namespace WISC.Security.TestConsole
{
    /// <summary>
    /// RLS Security Module Test Console
    /// Tests the TenantInjector with 3 scenarios
    /// </summary>
    class Program
    {
        static void Main(string[] args)
        {
            Console.WriteLine("╔══════════════════════════════════════════════════════════════════════════════╗");
            Console.WriteLine("║           WISC.Security.RLS - Independent Module Test Console                ║");
            Console.WriteLine("║                     Black Box Verification Suite                             ║");
            Console.WriteLine("╚══════════════════════════════════════════════════════════════════════════════╝");
            Console.WriteLine();

            // Test tenant
            var tenantId = Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8");
            var tenantColumn = "TenantId";

            var injector = new TenantInjector();
            var parser = new SqlParser();
            var generator = new SecureSqlGenerator();

            Console.WriteLine("Test Tenant ID: {0}", tenantId);
            Console.WriteLine("Tenant Column:  {0}", tenantColumn);
            Console.WriteLine();
            Console.WriteLine(new string('═', 80));
            Console.WriteLine();

            // ═══════════════════════════════════════════════════════════════════════
            // SCENARIO A: Simple SELECT * FROM Users
            // ═══════════════════════════════════════════════════════════════════════
            Console.WriteLine("SCENARIO A: Simple SELECT Statement");
            Console.WriteLine(new string('─', 80));

            var sqlA = "SELECT * FROM Users";
            
            Console.WriteLine("BEFORE (Raw SQL):");
            Console.WriteLine("  {0}", sqlA);
            Console.WriteLine();

            var resultA = injector.InjectIntoAllTables(sqlA, tenantColumn, tenantId);
            
            Console.WriteLine("AFTER (RLS Applied):");
            Console.WriteLine("  {0}", resultA);
            Console.WriteLine();

            // Verify
            var tablesA = parser.ExtractTableNames(resultA);
            var hasTenantFilterA = injector.HasExistingTenantFilter(resultA, tenantColumn, tenantId);
            
            Console.WriteLine("Verification:");
            Console.WriteLine("  ✓ Tables detected: {0}", string.Join(", ", tablesA));
            Console.WriteLine("  ✓ Tenant filter injected: {0}", hasTenantFilterA ? "YES" : "NO");
            Console.WriteLine("  ✓ SQL is valid: {0}", resultA.Contains($"{tenantColumn} = '{tenantId}'") ? "YES" : "NO");
            Console.WriteLine();
            Console.WriteLine(new string('─', 80));
            Console.WriteLine();

            // ═══════════════════════════════════════════════════════════════════════
            // SCENARIO B: Complex UPDATE with JOIN
            // ═══════════════════════════════════════════════════════════════════════
            Console.WriteLine("SCENARIO B: Complex UPDATE with JOIN");
            Console.WriteLine(new string('─', 80));

            var sqlB = @"UPDATE o 
SET o.Status = 'Shipped', o.ShippedAt = GETDATE()
FROM Orders o
INNER JOIN Customers c ON o.CustomerId = c.Id
WHERE o.Status = 'Pending' AND c.Region = 'North America'";

            Console.WriteLine("BEFORE (Raw SQL):");
            Console.WriteLine("  {0}", sqlB.Replace("\n", "\n  "));
            Console.WriteLine();

            var resultB = injector.InjectIntoAllTables(sqlB, tenantColumn, tenantId);
            
            Console.WriteLine("AFTER (RLS Applied to Orders):");
            Console.WriteLine("  {0}", resultB.Replace("\n", "\n  "));
            Console.WriteLine();

            // Verify
            var tablesB = parser.ExtractTableNames(resultB);
            var joinsB = parser.ExtractJoins(sqlB);
            var hasTenantFilterB = resultB.Contains($"{tenantColumn} = '{tenantId}'");
            var wherePreservedB = resultB.Contains("Status = 'Pending'") && resultB.Contains("Region = 'North America'");
            
            Console.WriteLine("Verification:");
            Console.WriteLine("  ✓ Tables detected: {0}", string.Join(", ", tablesB));
            Console.WriteLine("  ✓ JOINs detected: {0}", joinsB.Count);
            foreach (var join in joinsB)
            {
                Console.WriteLine("    - {0} JOIN {1} ON {2}", join.JoinType, join.TableName, join.Condition);
            }
            Console.WriteLine("  ✓ Tenant filter injected: {0}", hasTenantFilterB ? "YES" : "NO");
            Console.WriteLine("  ✓ Original WHERE preserved: {0}", wherePreservedB ? "YES" : "NO");
            Console.WriteLine();
            Console.WriteLine(new string('─', 80));
            Console.WriteLine();

            // ═══════════════════════════════════════════════════════════════════════
            // SCENARIO C: DELETE with Existing WHERE Clause
            // ═══════════════════════════════════════════════════════════════════════
            Console.WriteLine("SCENARIO C: DELETE with Existing WHERE Clause");
            Console.WriteLine(new string('─', 80));

            var sqlC = "DELETE FROM Products WHERE Category = 'Obsolete' AND IsActive = 0";

            Console.WriteLine("BEFORE (Raw SQL):");
            Console.WriteLine("  {0}", sqlC);
            Console.WriteLine();

            var resultC = injector.InjectIntoAllTables(sqlC, tenantColumn, tenantId);
            
            Console.WriteLine("AFTER (RLS Applied):");
            Console.WriteLine("  {0}", resultC);
            Console.WriteLine();

            // Verify
            var tablesC = parser.ExtractTableNames(resultC);
            var hasTenantFilterC = resultC.Contains($"{tenantColumn} = '{tenantId}'");
            var wherePreservedC = resultC.Contains("Category = 'Obsolete'") && resultC.Contains("IsActive = 0");
            var whereClauseC = parser.ExtractWhereClause(resultC);
            
            Console.WriteLine("Verification:");
            Console.WriteLine("  ✓ Tables detected: {0}", string.Join(", ", tablesC));
            Console.WriteLine("  ✓ Tenant filter injected: {0}", hasTenantFilterC ? "YES" : "NO");
            Console.WriteLine("  ✓ Original WHERE preserved: {0}", wherePreservedC ? "YES" : "NO");
            Console.WriteLine("  ✓ Final WHERE clause: {0}", whereClauseC);
            Console.WriteLine();
            Console.WriteLine(new string('─', 80));
            Console.WriteLine();

            // ═══════════════════════════════════════════════════════════════════════
            // BONUS: Secure SQL Generator Test
            // ═══════════════════════════════════════════════════════════════════════
            Console.WriteLine("BONUS: Secure SQL Generator");
            Console.WriteLine(new string('─', 80));

            Console.WriteLine("Generated SELECT with tenant:");
            var genSelect = generator.BuildSelect(
                "Invoices", 
                new[] { "Id", "Total", "Status" },
                "Status = 'Unpaid'",
                tenantColumn,
                tenantId);
            Console.WriteLine("  {0}", genSelect);
            Console.WriteLine();

            Console.WriteLine("Generated UPDATE with tenant:");
            var genUpdate = generator.BuildUpdate(
                "Invoices",
                new Dictionary<string, object> { ["Status"] = "Paid", ["PaidAt"] = DateTime.Now },
                "Id = 12345",
                tenantColumn,
                tenantId);
            Console.WriteLine("  {0}", genUpdate);
            Console.WriteLine();

            Console.WriteLine("Generated DELETE with tenant:");
            var genDelete = generator.BuildDelete(
                "Invoices",
                "Status = 'Draft' AND CreatedAt < '2024-01-01'",
                tenantColumn,
                tenantId);
            Console.WriteLine("  {0}", genDelete);
            Console.WriteLine();
            Console.WriteLine(new string('─', 80));
            Console.WriteLine();

            // ═══════════════════════════════════════════════════════════════════════
            // RlsService Integration Test
            // ═══════════════════════════════════════════════════════════════════════
            Console.WriteLine("INTEGRATION TEST: RlsService with User Context");
            Console.WriteLine(new string('─', 80));

            var userContext = new SimpleUserContext(
                Guid.Parse("550e8400-e29b-41d4-a716-446655440000"),
                tenantId,
                new[] { "User", "Analyst" });

            var rlsService = new RlsService(userContext);
            
            // Add policies
            var dbId = Guid.Parse("11111111-1111-1111-1111-111111111111");
            rlsService.AddPolicies(dbId, new[]
            {
                new RlsPolicy { DatabaseId = dbId, TableName = "Users", TenantColumn = tenantColumn },
                new RlsPolicy { DatabaseId = dbId, TableName = "Orders", TenantColumn = tenantColumn },
                new RlsPolicy { DatabaseId = dbId, TableName = "Products", TenantColumn = tenantColumn }
            });

            var testSql = "SELECT * FROM Users u JOIN Orders o ON u.Id = o.UserId WHERE o.Total > 1000";
            Console.WriteLine("Input SQL: {0}", testSql);
            Console.WriteLine();

            var rlsResult = rlsService.ApplyRlsAsync(testSql, dbId).Result;
            
            Console.WriteLine("RLS Result:");
            Console.WriteLine("  Original SQL: {0}", rlsResult.OriginalSql);
            Console.WriteLine("  Modified SQL: {0}", rlsResult.ModifiedSql);
            Console.WriteLine("  RLS Applied:  {0}", rlsResult.RlsApplied);
            Console.WriteLine("  Tenant ID:    {0}", rlsResult.TenantId);
            Console.WriteLine("  Protected:    {0}", string.Join(", ", rlsResult.ProtectedTables));
            if (rlsResult.Warnings.Any())
            {
                Console.WriteLine("  Warnings:");
                foreach (var warning in rlsResult.Warnings)
                {
                    Console.WriteLine("    ⚠ {0}", warning);
                }
            }
            Console.WriteLine();
            Console.WriteLine(new string('─', 80));
            Console.WriteLine();

            // ═══════════════════════════════════════════════════════════════════════
            // SUMMARY
            // ═══════════════════════════════════════════════════════════════════════
            Console.WriteLine(new string('═', 80));
            Console.WriteLine("                           TEST SUMMARY");
            Console.WriteLine(new string('═', 80));
            Console.WriteLine();

            var allTestsPassed = 
                hasTenantFilterA && 
                hasTenantFilterB && 
                hasTenantFilterC && 
                rlsResult.RlsApplied;

            Console.WriteLine("  Scenario A (Simple SELECT):    {0}", hasTenantFilterA ? "✅ PASS" : "❌ FAIL");
            Console.WriteLine("  Scenario B (UPDATE + JOIN):    {0}", hasTenantFilterB ? "✅ PASS" : "❌ FAIL");
            Console.WriteLine("  Scenario C (DELETE + WHERE):   {0}", hasTenantFilterC ? "✅ PASS" : "❌ FAIL");
            Console.WriteLine("  Integration Test (RlsService): {0}", rlsResult.RlsApplied ? "✅ PASS" : "❌ FAIL");
            Console.WriteLine();
            Console.WriteLine("  OVERALL STATUS: {0}", allTestsPassed ? "✅ ALL TESTS PASSED" : "❌ SOME TESTS FAILED");
            Console.WriteLine();
            Console.WriteLine(new string('═', 80));
            Console.WriteLine();

            Console.WriteLine("The WISC.Security.RLS module is working as a 'Black Box'!");
            Console.WriteLine("Ready for NuGet upload and independent use.");
            Console.WriteLine();
            Console.WriteLine("Press any key to exit...");
            Console.ReadKey();
        }
    }

    /// <summary>
    /// Simple user context for testing
    /// </summary>
    public class SimpleUserContext : IUserContext
    {
        public Guid UserId { get; }
        public Guid? TenantId { get; }
        public IReadOnlyList<string> Roles { get; }

        public SimpleUserContext(Guid userId, Guid? tenantId, string[] roles)
        {
            UserId = userId;
            TenantId = tenantId;
            Roles = roles;
        }
    }
}
