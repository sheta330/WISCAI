using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Npgsql;
using Oracle.ManagedDataAccess.Client;
using Wisc.Mind.Models;

namespace Wisc.Mind.Services
{
    /// <summary>
    /// Phase 3-1: Database Role Management Service
    /// Creates and manages restricted database users for AI operations
    /// Prevents AI from having db_owner or excessive privileges
    /// </summary>
    public interface IDatabaseRoleService
    {
        /// <summary>
        /// Validate that connection string uses restricted AI role (not db_owner)
        /// </summary>
        Task<RoleValidationResult> ValidateConnectionRoleAsync(
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Create AI-specific restricted role in target database
        /// </summary>
        Task<RoleCreationResult> CreateAiRoleAsync(
            string adminConnectionString,
            string dbType,
            string roleName = "ai_service_role",
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Grant specific permissions to AI role
        /// </summary>
        Task<bool> GrantPermissionsAsync(
            string adminConnectionString,
            string dbType,
            List<TablePermission> permissions,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Check current permissions for a database user
        /// </summary>
        Task<UserPermissionsResult> GetUserPermissionsAsync(
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Generate connection string with AI role (from admin connection)
        /// </summary>
        string GenerateAiConnectionString(
            string adminConnectionString,
            string dbType,
            string aiUserId,
            string aiPassword);
    }

    /// <summary>
    /// Implementation of database role management
    /// </summary>
    public class DatabaseRoleService : IDatabaseRoleService
    {
        private readonly ILogger<DatabaseRoleService> _logger;

        public DatabaseRoleService(ILogger<DatabaseRoleService> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Validate connection uses restricted role (not db_owner/sysadmin)
        /// </summary>
        public async Task<RoleValidationResult> ValidateConnectionRoleAsync(
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default)
        {
            try
            {
                using var connection = CreateConnection(connectionString, dbType);
                await connection.OpenAsync(cancellationToken);

                string checkRoleSql = dbType.ToLower() switch
                {
                    "postgresql" => @"
                        SELECT 
                            CASE 
                                WHEN pg_has_role(current_user, 'pg_superuser', 'MEMBER') THEN 'SUPERUSER'
                                WHEN pg_has_role(current_user, 'pg_execute_server_program', 'MEMBER') THEN 'DANGEROUS'
                                ELSE 'RESTRICTED'
                            END as role_type,
                            current_user as username,
                            array_agg(DISTINCT r.rolname) FILTER (WHERE r.rolname IS NOT NULL) as roles
                        FROM pg_roles r
                        WHERE pg_has_role(current_user, r.oid, 'MEMBER')",

                    "oracle" => @"
                        SELECT 
                            CASE 
                                WHEN dba_sys_privs.privilege IN ('DBA', 'SYSDBA', 'SYSOPER') THEN 'SUPERUSER'
                                ELSE 'RESTRICTED'
                            END as role_type,
                            user as username,
                            listagg(dba_sys_privs.privilege, ', ') as roles
                        FROM dba_sys_privs 
                        WHERE grantee = user",

                    _ => @"
                        SELECT 
                            CASE 
                                WHEN IS_SRVROLEMEMBER('sysadmin') = 1 THEN 'SUPERUSER'
                                WHEN IS_SRVROLEMEMBER('db_owner') = 1 THEN 'SUPERUSER'
                                WHEN IS_SRVROLEMEMBER('db_ddladmin') = 1 THEN 'DANGEROUS'
                                ELSE 'RESTRICTED'
                            END as role_type,
                            suser_sname() as username,
                            string_agg(dp.name, ', ') as roles
                        FROM sys.database_principals dp
                        JOIN sys.database_role_members drm ON dp.principal_id = drm.role_principal_id
                        JOIN sys.database_principals u ON drm.member_principal_id = u.principal_id
                        WHERE u.name = user_name()"
                };

                using var command = connection.CreateCommand();
                command.CommandText = checkRoleSql;

                using var reader = await command.ExecuteReaderAsync(cancellationToken);
                if (await reader.ReadAsync(cancellationToken))
                {
                    var roleType = reader.GetString(0);
                    var username = reader.GetString(1);
                    var roles = reader.IsDBNull(2) ? "" : reader.GetString(2);

                    bool isRestricted = roleType == "RESTRICTED";

                    if (!isRestricted)
                    {
                        _logger.LogError(
                            "🚨 SECURITY ALERT: AI connection using privileged role | User: {User} | RoleType: {RoleType} | Roles: {Roles}",
                            username, roleType, roles);
                    }
                    else
                    {
                        _logger.LogInformation(
                            "✅ Connection role validated | User: {User} | Type: {RoleType}",
                            username, roleType);
                    }

                    return new RoleValidationResult
                    {
                        IsValid = isRestricted,
                        Username = username,
                        RoleType = roleType,
                        Roles = roles.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Trim()).ToList(),
                        ErrorMessage = isRestricted ? null : $"User has excessive privileges: {roleType}. AI should use restricted role."
                    };
                }

                return new RoleValidationResult
                {
                    IsValid = false,
                    ErrorMessage = "Could not determine user role"
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to validate connection role");
                return new RoleValidationResult
                {
                    IsValid = false,
                    ErrorMessage = $"Validation error: {ex.Message}"
                };
            }
        }

        /// <summary>
        /// Create AI-specific restricted role in database
        /// </summary>
        public async Task<RoleCreationResult> CreateAiRoleAsync(
            string adminConnectionString,
            string dbType,
            string roleName = "ai_service_role",
            CancellationToken cancellationToken = default)
        {
            try
            {
                using var connection = CreateConnection(adminConnectionString, dbType);
                await connection.OpenAsync(cancellationToken);

                var createdPermissions = new List<string>();
                string? password = null;

                switch (dbType.ToLower())
                {
                    case "postgresql":
                        password = GenerateSecurePassword();
                        var pgSql = $@"
                            DO $$
                            BEGIN
                                IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{roleName}') THEN
                                    CREATE ROLE {roleName} WITH LOGIN PASSWORD '{password}';
                                    ALTER ROLE {roleName} SET statement_timeout = '30s';
                                    ALTER ROLE {roleName} SET log_min_duration_statement = 1000;
                                END IF;
                            END
                            $$;";
                        await ExecuteCommandAsync(connection, pgSql, cancellationToken);
                        createdPermissions.Add("Role created with LOGIN and timeout limits");
                        break;

                    case "oracle":
                        password = GenerateSecurePassword();
                        var oraSql = $@"
                            BEGIN
                                EXECUTE IMMEDIATE 'CREATE USER {roleName} IDENTIFIED BY {password}';
                                EXECUTE IMMEDIATE 'GRANT CREATE SESSION TO {roleName}';
                                EXECUTE IMMEDIATE 'ALTER USER {roleName} DEFAULT TABLESPACE users QUOTA 0 ON users';
                            EXCEPTION
                                WHEN OTHERS THEN
                                    IF SQLCODE != -01920 THEN -- user exists
                                        RAISE;
                                    END IF;
                            END;";
                        await ExecuteCommandAsync(connection, oraSql, cancellationToken);
                        createdPermissions.Add("User created with SESSION only, no quota");
                        break;

                    default: // SQL Server
                        password = GenerateSecurePassword();
                        var sql = $@"
                            IF NOT EXISTS (SELECT * FROM sys.server_principals WHERE name = '{roleName}')
                            BEGIN
                                CREATE LOGIN {roleName} WITH PASSWORD = '{password}', CHECK_POLICY = ON;
                            END

                            IF NOT EXISTS (SELECT * FROM sys.database_principals WHERE name = '{roleName}')
                            BEGIN
                                CREATE USER {roleName} FOR LOGIN {roleName};
                                ALTER ROLE db_datareader ADD MEMBER {roleName};
                            END";
                        await ExecuteCommandAsync(connection, sql, cancellationToken);
                        createdPermissions.Add("Login and user created with db_datareader only");
                        break;
                }

                _logger.LogInformation(
                    "✅ AI role '{RoleName}' created/verified for {DbType}",
                    roleName, dbType);

                return new RoleCreationResult
                {
                    Success = true,
                    RoleName = roleName,
                    GeneratedPassword = password,
                    Permissions = createdPermissions
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create AI role '{RoleName}'", roleName);
                return new RoleCreationResult
                {
                    Success = false,
                    RoleName = roleName,
                    ErrorMessage = ex.Message
                };
            }
        }

        /// <summary>
        /// Grant specific table permissions to AI role
        /// </summary>
        public async Task<bool> GrantPermissionsAsync(
            string adminConnectionString,
            string dbType,
            List<TablePermission> permissions,
            CancellationToken cancellationToken = default)
        {
            try
            {
                using var connection = CreateConnection(adminConnectionString, dbType);
                await connection.OpenAsync(cancellationToken);

                foreach (var perm in permissions)
                {
                    var operations = string.Join(", ", perm.Operations.Select(o => MapOperation(o)));

                    string grantSql = dbType.ToLower() switch
                    {
                        "postgresql" => $"GRANT {operations} ON {perm.Schema}.{perm.TableName} TO {perm.RoleName};",
                        "oracle" => $"GRANT {operations} ON {perm.Schema}.{perm.TableName} TO {perm.RoleName};",
                        _ => $"GRANT {operations} ON {perm.Schema}.{perm.TableName} TO {perm.RoleName};"
                    };

                    await ExecuteCommandAsync(connection, grantSql, cancellationToken);

                    _logger.LogInformation(
                        "Granted {Operations} on {Schema}.{Table} to {Role}",
                        operations, perm.Schema, perm.TableName, perm.RoleName);
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to grant permissions");
                return false;
            }
        }

        /// <summary>
        /// Get current user permissions
        /// </summary>
        public async Task<UserPermissionsResult> GetUserPermissionsAsync(
            string connectionString,
            string dbType,
            CancellationToken cancellationToken = default)
        {
            try
            {
                using var connection = CreateConnection(connectionString, dbType);
                await connection.OpenAsync(cancellationToken);

                var permissions = new List<string>();
                string username = "unknown";

                string query = dbType.ToLower() switch
                {
                    "postgresql" => @"
                        SELECT 
                            current_user as username,
                            privilege_type
                        FROM information_schema.table_privileges
                        WHERE grantee = current_user
                        GROUP BY privilege_type",

                    "oracle" => @"
                        SELECT 
                            user as username,
                            privilege
                        FROM session_privs",

                    _ => @"
                        SELECT 
                            user_name() as username,
                            permission_name
                        FROM fn_my_permissions(NULL, 'DATABASE')"
                };

                using var command = connection.CreateCommand();
                command.CommandText = query;

                using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    username = reader.GetString(0);
                    permissions.Add(reader.GetString(1));
                }

                return new UserPermissionsResult
                {
                    Success = true,
                    Username = username,
                    Permissions = permissions.Distinct().ToList()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get user permissions");
                return new UserPermissionsResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        }

        /// <summary>
        /// Generate connection string with AI credentials
        /// </summary>
        public string GenerateAiConnectionString(
            string adminConnectionString,
            string dbType,
            string aiUserId,
            string aiPassword)
        {
            var builder = new DbConnectionStringBuilder { ConnectionString = adminConnectionString };

            switch (dbType.ToLower())
            {
                case "postgresql":
                    builder["User Id"] = aiUserId;
                    builder["Password"] = aiPassword;
                    builder["Pooling"] = "true";
                    builder["Max Pool Size"] = "10";
                    break;

                case "oracle":
                    builder["User ID"] = aiUserId;
                    builder["Password"] = aiPassword;
                    break;

                default: // SQL Server
                    builder["User ID"] = aiUserId;
                    builder["Password"] = aiPassword;
                    builder["Application Name"] = "WISC_AI_Service";
                    break;
            }

            return builder.ConnectionString;
        }

        #region Private Helpers

        private DbConnection CreateConnection(string connectionString, string dbType)
        {
            return dbType.ToLower() switch
            {
                "postgresql" => new NpgsqlConnection(connectionString),
                "oracle" => new OracleConnection(connectionString),
                _ => new SqlConnection(connectionString)
            };
        }

        private async Task ExecuteCommandAsync(DbConnection connection, string sql, CancellationToken cancellationToken)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 60;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        private string MapOperation(string operation)
        {
            return operation.ToUpper() switch
            {
                "SELECT" => "SELECT",
                "INSERT" => "INSERT",
                "UPDATE" => "UPDATE",
                "DELETE" => "DELETE",
                _ => "SELECT"
            };
        }

        private string GenerateSecurePassword()
        {
            const string chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!@#$%^&*";
            var random = new Random();
            return new string(Enumerable.Repeat(chars, 24)
                .Select(s => s[random.Next(s.Length)]).ToArray());
        }

        #endregion
    }

    #region Result Models

    public class RoleValidationResult
    {
        public bool IsValid { get; set; }
        public string? Username { get; set; }
        public string? RoleType { get; set; }
        public List<string> Roles { get; set; } = new();
        public string? ErrorMessage { get; set; }
    }

    public class RoleCreationResult
    {
        public bool Success { get; set; }
        public string? RoleName { get; set; }
        public string? GeneratedPassword { get; set; }
        public List<string> Permissions { get; set; } = new();
        public string? ErrorMessage { get; set; }
    }

    public class UserPermissionsResult
    {
        public bool Success { get; set; }
        public string? Username { get; set; }
        public List<string> Permissions { get; set; } = new();
        public string? ErrorMessage { get; set; }
    }

    public class TablePermission
    {
        public string RoleName { get; set; } = string.Empty;
        public string Schema { get; set; } = "dbo";
        public string TableName { get; set; } = string.Empty;
        public List<string> Operations { get; set; } = new() { "SELECT" };
    }

    #endregion
}
