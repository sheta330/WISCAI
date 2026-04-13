using System;
using System.Collections.Generic;

namespace Wisc.Mind.Domain.Entities
{
    public class DatabasesRegistry
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string DbName { get; set; } = string.Empty;
        public string DbType { get; set; } = string.Empty; // "SQLServer" or "Oracle"
        public string ConnectionString { get; set; } = string.Empty; // Should be encrypted in production
        public string? DbDescription { get; set; }

        // Navigation Properties
        public ICollection<DatabaseTable> Tables { get; set; } = new List<DatabaseTable>();
    }
}