using System;
using System.Collections.Generic;

namespace Wisc.Mind.Domain.Entities
{
    public enum DescriptionSource
    {
        Unknown = 0,
        UserDefined = 1,
        ImportedFromDb = 2,
        AIGenerated = 3,
        AIEnhanced = 4
    }

    public class DatabaseTable
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid DatabaseId { get; set; }
        public string TableName { get; set; } = string.Empty;
        public string? TableDescription { get; set; }
        public DescriptionSource DescriptionSource { get; set; } = DescriptionSource.Unknown;
        public bool IsCore { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Navigation Properties
        public DatabasesRegistry Database { get; set; } = null!;
        public ICollection<TableColumn> Columns { get; set; } = new List<TableColumn>();
    }
}