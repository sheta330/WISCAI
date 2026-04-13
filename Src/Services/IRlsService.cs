using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Wisc.Mind.Models;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// CRIT-1: Row-Level Security Service Interface
    /// </summary>
    public interface IRlsService
    {
        /// <summary>
        /// Apply RLS filters to SQL query
        /// </summary>
        /// <param name="sql">Original SQL query</param>
        /// <param name="databaseId">Target database ID</param>
        /// <returns>RLS rewrite result with secured SQL</returns>
        /// <exception cref="RlsSecurityException">If tenant isolation cannot be guaranteed</exception>
        Task<RlsRewriteResult> ApplyRlsAsync(string sql, Guid databaseId);
        
        /// <summary>
        /// Check if user can bypass RLS for a specific table
        /// </summary>
        /// <param name="tableName">Table to check</param>
        /// <returns>True if RLS can be bypassed</returns>
        bool CanBypassRls(string? tableName = null);
        
        /// <summary>
        /// Get active RLS policies for a database
        /// </summary>
        Task<IList<RowSecurityPolicy>> GetPoliciesAsync(Guid databaseId);
        
        /// <summary>
        /// Verify RLS column index exists (performance check)
        /// </summary>
        Task VerifyRlsIndexAsync(string connectionString, string tableName, string rlsColumn);
    }
    
    /// <summary>
    /// RLS Security Exception - Fail Closed
    /// </summary>
    public class RlsSecurityException : Exception
    {
        public RlsSecurityException(string message) : base(message) { }
        public RlsSecurityException(string message, Exception inner) : base(message, inner) { }
    }
}
