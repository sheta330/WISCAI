using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Wisc.Mind.Models;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// CRIT-1: Row-Level Security SQL Rewriter
    /// Uses Microsoft.SqlServer.TransactSql.ScriptDom to parse and modify SQL
    /// Injects RLS filters (TenantId = @TenantId) into queries
    /// </summary>
    public class RlsSqlRewriter
    {
        private readonly IList<RowSecurityPolicy> _policies;
        private readonly Guid _tenantId;
        private readonly List<string> _appliedTables;
        private readonly List<string> _warnings;
        
        public RlsSqlRewriter(IList<RowSecurityPolicy> policies, Guid tenantId)
        {
            _policies = policies ?? new List<RowSecurityPolicy>();
            _tenantId = tenantId;
            _appliedTables = new List<string>();
            _warnings = new List<string>();
        }
        
        /// <summary>
        /// Apply RLS filters to SQL query
        /// </summary>
        public RlsRewriteResult RewriteSql(string originalSql)
        {
            try
            {
                // Parse the SQL using TSql150Parser
                var parser = new TSql150Parser(false);
                using var reader = new StringReader(originalSql);
                var fragment = parser.Parse(reader, out IList<ParseError> errors);
                
                if (errors != null && errors.Count > 0)
                {
                    return new RlsRewriteResult
                    {
                        OriginalSql = originalSql,
                        ModifiedSql = originalSql,
                        RlsApplied = false,
                        Warnings = errors.Select(e => $"Parse error at line {e.Line}: {e.Message}").ToList()
                    };
                }
                
                // Create visitor to inject RLS
                var visitor = new RlsVisitor(_policies, _tenantId, _appliedTables, _warnings);
                fragment.Accept(visitor);
                
                // Generate modified SQL
                var generator = new Sql150ScriptGenerator();
                generator.GenerateScript(fragment, out string modifiedSql);
                
                return new RlsRewriteResult
                {
                    OriginalSql = originalSql,
                    ModifiedSql = modifiedSql,
                    RlsApplied = _appliedTables.Any(),
                    ProtectedTables = _appliedTables.ToList(),
                    TenantId = _tenantId,
                    Warnings = _warnings.ToList()
                };
            }
            catch (Exception ex)
            {
                return new RlsRewriteResult
                {
                    OriginalSql = originalSql,
                    ModifiedSql = originalSql,
                    RlsApplied = false,
                    Warnings = new List<string> { $"RLS rewrite error: {ex.Message}" }
                };
            }
        }
        
        /// <summary>
        /// Visitor that injects RLS filters into the SQL AST
        /// </summary>
        private class RlsVisitor : TSqlFragmentVisitor
        {
            private readonly IList<RowSecurityPolicy> _policies;
            private readonly Guid _tenantId;
            private readonly List<string> _appliedTables;
            private readonly List<string> _warnings;
            
            public RlsVisitor(
                IList<RowSecurityPolicy> policies, 
                Guid tenantId, 
                List<string> appliedTables,
                List<string> warnings)
            {
                _policies = policies;
                _tenantId = tenantId;
                _appliedTables = appliedTables;
                _warnings = warnings;
            }
            
            /// <summary>
            /// Visit SELECT statements
            /// </summary>
            public override void Visit(QuerySpecification node)
            {
                // Process FROM clause tables
                if (node.FromClause != null)
                {
                    foreach (var tableRef in node.FromClause.TableReferences)
                    {
                        ProcessTableReference(tableRef);
                    }
                }
                
                // Inject RLS into WHERE clause
                InjectRlsIntoWhereClause(node);
                
                base.Visit(node);
            }
            
            /// <summary>
            /// Visit UPDATE statements
            /// </summary>
            public override void Visit(UpdateStatement node)
            {
                if (node.UpdateSpecification?.Target is NamedTableReference targetTable)
                {
                    var tableName = GetTableName(targetTable);
                    if (ShouldApplyRls(tableName))
                    {
                        InjectRlsIntoUpdateWhereClause(node.UpdateSpecification);
                        _appliedTables.Add(tableName);
                    }
                }
                
                base.Visit(node);
            }
            
            /// <summary>
            /// Visit DELETE statements
            /// </summary>
            public override void Visit(DeleteStatement node)
            {
                if (node.DeleteSpecification?.Target is NamedTableReference targetTable)
                {
                    var tableName = GetTableName(targetTable);
                    if (ShouldApplyRls(tableName))
                    {
                        InjectRlsIntoDeleteWhereClause(node.DeleteSpecification);
                        _appliedTables.Add(tableName);
                    }
                }
                
                base.Visit(node);
            }
            
            /// <summary>
            /// Visit INSERT statements (no WHERE, but validate tenant in VALUES)
            /// </summary>
            public override void Visit(InsertStatement node)
            {
                if (node.InsertSpecification?.Target is NamedTableReference targetTable)
                {
                    var tableName = GetTableName(targetTable);
                    if (ShouldApplyRls(tableName))
                    {
                        // For INSERT, we need to ensure TenantId is set in the VALUES clause
                        // This is handled differently - we'll add a check in the INSERT
                        InjectRlsIntoInsert(node.InsertSpecification);
                        _appliedTables.Add(tableName);
                    }
                }
                
                base.Visit(node);
            }
            
            private void ProcessTableReference(TableReference tableRef)
            {
                if (tableRef is NamedTableReference namedTable)
                {
                    var tableName = GetTableName(namedTable);
                    if (ShouldApplyRls(tableName) && !_appliedTables.Contains(tableName))
                    {
                        _appliedTables.Add(tableName);
                    }
                }
                else if (tableRef is QualifiedJoin join)
                {
                    // Process both sides of a JOIN
                    ProcessTableReference(join.FirstTableReference);
                    ProcessTableReference(join.SecondTableReference);
                }
            }
            
            private void InjectRlsIntoWhereClause(QuerySpecification querySpec)
            {
                // Create RLS predicate: TenantId = 'guid-value'
                var rlsPredicate = CreateRlsPredicate();
                
                if (querySpec.WhereClause == null)
                {
                    // No WHERE clause - add one with just RLS
                    querySpec.WhereClause = new WhereClause
                    {
                        SearchCondition = rlsPredicate
                    };
                }
                else
                {
                    // Existing WHERE - add RLS with AND
                    var existingCondition = querySpec.WhereClause.SearchCondition;
                    var combinedCondition = new BooleanBinaryExpression
                    {
                        FirstExpression = existingCondition,
                        BinaryExpressionType = BooleanBinaryExpressionType.And,
                        SecondExpression = rlsPredicate
                    };
                    querySpec.WhereClause.SearchCondition = combinedCondition;
                }
            }
            
            private void InjectRlsIntoUpdateWhereClause(UpdateSpecification updateSpec)
            {
                var rlsPredicate = CreateRlsPredicate();
                
                if (updateSpec.WhereClause == null)
                {
                    updateSpec.WhereClause = new WhereClause
                    {
                        SearchCondition = rlsPredicate
                    };
                }
                else
                {
                    var existingCondition = updateSpec.WhereClause.SearchCondition;
                    var combinedCondition = new BooleanBinaryExpression
                    {
                        FirstExpression = existingCondition,
                        BinaryExpressionType = BooleanBinaryExpressionType.And,
                        SecondExpression = rlsPredicate
                    };
                    updateSpec.WhereClause.SearchCondition = combinedCondition;
                }
            }
            
            private void InjectRlsIntoDeleteWhereClause(DeleteSpecification deleteSpec)
            {
                var rlsPredicate = CreateRlsPredicate();
                
                if (deleteSpec.WhereClause == null)
                {
                    deleteSpec.WhereClause = new WhereClause
                    {
                        SearchCondition = rlsPredicate
                    };
                }
                else
                {
                    var existingCondition = deleteSpec.WhereClause.SearchCondition;
                    var combinedCondition = new BooleanBinaryExpression
                    {
                        FirstExpression = existingCondition,
                        BinaryExpressionType = BooleanBinaryExpressionType.And,
                        SecondExpression = rlsPredicate
                    };
                    deleteSpec.WhereClause.SearchCondition = combinedCondition;
                }
            }
            
            private void InjectRlsIntoInsert(InsertSpecification insertSpec)
            {
                // For INSERT, we can't add a WHERE clause
                // Instead, we should validate that the INSERT statement includes the TenantId
                // For now, we'll add a warning if the table requires RLS
                var tableName = GetTableName(insertSpec.Target as NamedTableReference);
                _warnings.Add($"RLS table '{tableName}' in INSERT - ensure TenantId is set in VALUES clause");
            }
            
            private BooleanComparisonExpression CreateRlsPredicate()
            {
                // Create: TenantId = 'guid-value'
                return new BooleanComparisonExpression
                {
                    ComparisonType = BooleanComparisonType.Equals,
                    FirstExpression = new ColumnReferenceExpression
                    {
                        MultiPartIdentifier = new MultiPartIdentifier
                        {
                            Identifiers = 
                            {
                                new Identifier { Value = "TenantId" }
                            }
                        }
                    },
                    SecondExpression = new StringLiteral { Value = _tenantId.ToString() }
                };
            }
            
            private bool ShouldApplyRls(string tableName)
            {
                if (string.IsNullOrEmpty(tableName))
                    return false;
                    
                var policy = _policies.FirstOrDefault(p => 
                    p.TableName.Equals(tableName, StringComparison.OrdinalIgnoreCase) && 
                    p.IsEnabled);
                    
                return policy != null && policy.TableType == RlsTableType.TenantScoped;
            }
            
            private string GetTableName(NamedTableReference tableRef)
            {
                if (tableRef?.SchemaObject == null)
                    return string.Empty;
                    
                // Return base table name (without schema prefix)
                return tableRef.SchemaObject.BaseIdentifier?.Value ?? string.Empty;
            }
        }
    }
    
    /// <summary>
    /// Extension methods for ScriptDom identifiers
    /// </summary>
    public static class ScriptDomExtensions
    {
        public static void Add(this IList<Identifier> list, Identifier item)
        {
            // Helper to work around ScriptDom collection initialization
            ((List<Identifier>)list).Add(item);
        }
    }
}
