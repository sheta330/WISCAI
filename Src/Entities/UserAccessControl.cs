using System;

namespace Wisc.Mind.Domain.Entities
{
    /// <summary>
    /// User Access Control - Security and Permissions
    /// </summary>
    public class UserAccessControl
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid UserId { get; set; }
        public Guid DatabaseId { get; set; }
        public string? AllowedTables { get; set; } // JSON: ["Sales", "Inventory"]
        public string AccessLevel { get; set; } = "READ"; // READ, WRITE, ADMIN
        public bool CanViewSensitive { get; set; } = false;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Navigation
        public DatabasesRegistry Database { get; set; } = null!;
    }
}
