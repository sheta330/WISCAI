using System;
using Microsoft.EntityFrameworkCore;
using Wisc.Mind.Domain.Entities;
using Wisc.Mind.Models; // CRIT-1: RowSecurityPolicy
using Wisc.Mind.Services; // Task 9: QueryAuditLog

namespace Wisc.Mind.Infrastructure.Data
{
    /// <summary>
    /// WISC Mind Database Context - Self-contained PostgreSQL DbContext
    /// </summary>
    public class WiscMindDbContext : DbContext
    {
        public WiscMindDbContext(DbContextOptions<WiscMindDbContext> options) : base(options)
        {
            // Diagnostic: Log connection info
            var connectionString = Database.GetDbConnection().ConnectionString;
            var databaseName = Database.GetDbConnection().Database;
            Console.WriteLine($"🗄️ DB Connection: Host={Database.GetDbConnection().DataSource}, Database={databaseName}");
        }

        // Core Tables
        public DbSet<DatabasesRegistry> DatabasesRegistry { get; set; }
        public DbSet<DatabaseTable> DatabaseTables { get; set; }
        public DbSet<TableColumn> TableColumns { get; set; }
        public DbSet<TableRelationship> TableRelationships { get; set; }

        // AI Agent Tables
        public DbSet<AgentPrompt> AgentPrompts { get; set; }
        public DbSet<SemanticSearchIndex> SemanticSearchIndices { get; set; }
        public DbSet<AiSession> AiSessions { get; set; }
        public DbSet<AgentInteraction> AgentInteractions { get; set; }
        public DbSet<ExecutionLog> ExecutionLogs { get; set; }

        // Security & Rules
        public DbSet<UserAccessControl> UserAccessControls { get; set; }
        public DbSet<BusinessRule> BusinessRules { get; set; }
        public DbSet<IntentBusinessRule> IntentBusinessRules { get; set; }
        public DbSet<LearningRepo> LearningRepos { get; set; }

        // Task 9: Audit Trail
        public DbSet<QueryAuditLog> QueryAuditLogs { get; set; }

        // CRIT-2: Outbox Pattern for Transaction-Audit Atomicity
        public DbSet<TransactionOutbox> TransactionOutboxes { get; set; }

        // CRIT-1: Row-Level Security Policies
        public DbSet<RowSecurityPolicy> RowSecurityPolicies { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configure table names explicitly (PostgreSQL case sensitivity fix)
            modelBuilder.Entity<DatabasesRegistry>().ToTable("DatabasesRegistry");
            modelBuilder.Entity<DatabaseTable>().ToTable("DatabaseTables");
            modelBuilder.Entity<TableColumn>().ToTable("TableColumns");
            modelBuilder.Entity<TableRelationship>().ToTable("TableRelationships");
            modelBuilder.Entity<AgentPrompt>().ToTable("AgentPrompts");
            modelBuilder.Entity<SemanticSearchIndex>().ToTable("SemanticSearchIndices");
            modelBuilder.Entity<AiSession>().ToTable("AiSessions");
            modelBuilder.Entity<AgentInteraction>().ToTable("AgentInteractions");
            modelBuilder.Entity<ExecutionLog>().ToTable("ExecutionLogs");
            modelBuilder.Entity<UserAccessControl>().ToTable("UserAccessControls");
            modelBuilder.Entity<BusinessRule>().ToTable("BusinessRules");
            modelBuilder.Entity<IntentBusinessRule>().ToTable("IntentBusinessRules");
            modelBuilder.Entity<LearningRepo>().ToTable("LearningRepos");
            modelBuilder.Entity<QueryAuditLog>().ToTable("QueryAuditLogs");
            modelBuilder.Entity<TransactionOutbox>().ToTable("TransactionOutboxes");

            // Configure UUID generation
            modelBuilder.Entity<DatabasesRegistry>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<DatabaseTable>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<TableColumn>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<TableRelationship>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<AgentPrompt>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<SemanticSearchIndex>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<AiSession>()
                .HasKey(e => e.SessionId);

            modelBuilder.Entity<AiSession>()
                .Property(e => e.SessionId)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<AgentInteraction>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<ExecutionLog>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<UserAccessControl>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<BusinessRule>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<IntentBusinessRule>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<IntentBusinessRule>()
                .HasIndex(e => new { e.IntentName, e.DatabaseId, e.IsActive })
                .HasDatabaseName("IX_IntentBusinessRules_Intent_Database_Active");

            modelBuilder.Entity<LearningRepo>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            // Task 9: QueryAuditLog configuration
            modelBuilder.Entity<QueryAuditLog>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<QueryAuditLog>()
                .HasIndex(e => new { e.DatabaseId, e.ExecutedAt })
                .HasDatabaseName("IX_QueryAuditLogs_DatabaseId_ExecutedAt");

            modelBuilder.Entity<QueryAuditLog>()
                .HasIndex(e => new { e.UserId, e.ExecutedAt })
                .HasDatabaseName("IX_QueryAuditLogs_UserId_ExecutedAt");

            modelBuilder.Entity<QueryAuditLog>()
                .HasIndex(e => e.Success)
                .HasDatabaseName("IX_QueryAuditLogs_Success");

            // CRIT-2: TransactionOutbox configuration
            modelBuilder.Entity<TransactionOutbox>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");

            modelBuilder.Entity<TransactionOutbox>()
                .HasIndex(e => new { e.Status, e.CreatedAt })
                .HasDatabaseName("IX_TransactionOutboxes_Status_CreatedAt");

            modelBuilder.Entity<TransactionOutbox>()
                .HasIndex(e => e.TransactionId)
                .HasDatabaseName("IX_TransactionOutboxes_TransactionId");

            modelBuilder.Entity<TransactionOutbox>()
                .HasIndex(e => new { e.Status, e.RetryCount })
                .HasDatabaseName("IX_TransactionOutboxes_Status_RetryCount");

            // CRIT-1: RowSecurityPolicy configuration
            modelBuilder.Entity<RowSecurityPolicy>().ToTable("RowSecurityPolicies");
            
            modelBuilder.Entity<RowSecurityPolicy>()
                .Property(e => e.Id)
                .HasDefaultValueSql("gen_random_uuid()");
            
            modelBuilder.Entity<RowSecurityPolicy>()
                .HasIndex(e => new { e.DatabaseId, e.TableName })
                .HasDatabaseName("IX_RowSecurityPolicies_Database_Table")
                .IsUnique();
            
            modelBuilder.Entity<RowSecurityPolicy>()
                .HasIndex(e => e.IsEnabled)
                .HasDatabaseName("IX_RowSecurityPolicies_IsEnabled");

            // Unique constraints
            modelBuilder.Entity<DatabaseTable>()
                .HasIndex(e => new { e.DatabaseId, e.TableName })
                .IsUnique();

            modelBuilder.Entity<TableColumn>()
                .HasIndex(e => new { e.TableId, e.ColumnName })
                .IsUnique();

            modelBuilder.Entity<AgentPrompt>()
                .HasIndex(e => e.AgentName)
                .IsUnique();

            modelBuilder.Entity<SemanticSearchIndex>()
                .HasIndex(e => new { e.TargetType, e.TargetId })
                .IsUnique();

            // Relationships
            modelBuilder.Entity<DatabaseTable>()
                .HasOne(e => e.Database)
                .WithMany(e => e.Tables)
                .HasForeignKey(e => e.DatabaseId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<TableColumn>()
                .HasOne(e => e.Table)
                .WithMany(e => e.Columns)
                .HasForeignKey(e => e.TableId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<TableRelationship>()
                .HasOne(e => e.SourceTable)
                .WithMany()
                .HasForeignKey(e => e.SourceTableId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TableRelationship>()
                .HasOne(e => e.TargetTable)
                .WithMany()
                .HasForeignKey(e => e.TargetTableId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AgentInteraction>()
                .HasOne(e => e.Session)
                .WithMany(e => e.AgentInteractions)
                .HasForeignKey(e => e.SessionId);

            modelBuilder.Entity<ExecutionLog>()
                .HasOne(e => e.Session)
                .WithMany(e => e.ExecutionLogs)
                .HasForeignKey(e => e.SessionId);

            modelBuilder.Entity<UserAccessControl>()
                .HasOne(e => e.Database)
                .WithMany()
                .HasForeignKey(e => e.DatabaseId);

            modelBuilder.Entity<BusinessRule>()
                .HasOne(e => e.Database)
                .WithMany()
                .HasForeignKey(e => e.DatabaseId);
        }
    }
}
