using Microsoft.Data.SqlClient;

namespace EventWall.Api.Data;

public enum RuntimeSqlAccessMode
{
    Sql,
    Entra,
    Transition
}

public enum RuntimeSqlRole
{
    Public,
    Submission,
    Admin
}

public sealed record RuntimeSqlIdentity(string Name, Guid ClientId);

public static class RuntimeDatabaseAccess
{
    public static IReadOnlyList<RuntimeSqlRole> Roles { get; } =
        [RuntimeSqlRole.Public, RuntimeSqlRole.Submission, RuntimeSqlRole.Admin];

    public static RuntimeSqlAccessMode ParseMode(string? value) =>
        string.IsNullOrWhiteSpace(value) ? RuntimeSqlAccessMode.Sql : value.Trim().ToLowerInvariant() switch
        {
            "sql" => RuntimeSqlAccessMode.Sql,
            "entra" => RuntimeSqlAccessMode.Entra,
            "transition" => RuntimeSqlAccessMode.Transition,
            _ => throw new InvalidOperationException("EVENTWALL_SQL_AUTH_MODE must be sql, entra, or transition.")
        };

    public static string PasswordUser(RuntimeSqlRole role) => role switch
    {
        RuntimeSqlRole.Public => "eventwall_public",
        RuntimeSqlRole.Submission => "eventwall_submission",
        RuntimeSqlRole.Admin => "eventwall_admin",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    public static string PasswordVariable(RuntimeSqlRole role) => role switch
    {
        RuntimeSqlRole.Public => "EVENTWALL_PUBLIC_SQL_PASSWORD",
        RuntimeSqlRole.Submission => "EVENTWALL_SUBMISSION_SQL_PASSWORD",
        RuntimeSqlRole.Admin => "EVENTWALL_ADMIN_SQL_PASSWORD",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    public static string IdentityNameVariable(RuntimeSqlRole role) => role switch
    {
        RuntimeSqlRole.Public => "EVENTWALL_PUBLIC_SQL_PRINCIPAL_NAME",
        RuntimeSqlRole.Submission => "EVENTWALL_SUBMISSION_SQL_PRINCIPAL_NAME",
        RuntimeSqlRole.Admin => "EVENTWALL_ADMIN_SQL_PRINCIPAL_NAME",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    public static string IdentityClientIdVariable(RuntimeSqlRole role) => role switch
    {
        RuntimeSqlRole.Public => "EVENTWALL_PUBLIC_SQL_CLIENT_ID",
        RuntimeSqlRole.Submission => "EVENTWALL_SUBMISSION_SQL_CLIENT_ID",
        RuntimeSqlRole.Admin => "EVENTWALL_ADMIN_SQL_CLIENT_ID",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    public static RuntimeSqlIdentity ReadIdentity(RuntimeSqlRole role, Func<string, string?> read)
    {
        var nameVariable = IdentityNameVariable(role);
        var idVariable = IdentityClientIdVariable(role);
        return ReadIdentity(nameVariable, idVariable, read, role);
    }

    public static RuntimeSqlIdentity ReadDeploymentIdentity(Func<string, string?> read) =>
        ReadIdentity("EVENTWALL_DEPLOYMENT_SQL_PRINCIPAL_NAME", "EVENTWALL_DEPLOYMENT_SQL_CLIENT_ID", read, null);

    private static RuntimeSqlIdentity ReadIdentity(string nameVariable, string idVariable, Func<string, string?> read, RuntimeSqlRole? role)
    {
        var name = read(nameVariable);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Contains('\0') ||
            Roles.Any(existingRole => name.Equals(PasswordUser(existingRole), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"{nameVariable} must name a distinct SQL principal (1-128 characters).");
        }
        var configuredId = read(idVariable);
        if (string.IsNullOrWhiteSpace(configuredId) &&
            !string.IsNullOrWhiteSpace(read(idVariable.Replace("_CLIENT_ID", "_PRINCIPAL_ID"))))
        {
            throw new InvalidOperationException($"{idVariable} is required; managed-identity SQL users use the client ID, not the object ID.");
        }
        if (!Guid.TryParse(configuredId, out var clientId) || clientId == Guid.Empty)
        {
            throw new InvalidOperationException($"{idVariable} must be the managed identity client ID (a non-empty GUID), not its object ID.");
        }
        if (role is null && name.Equals("dbo", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{nameVariable} cannot be dbo.");
        }
        return new RuntimeSqlIdentity(name, clientId);
    }

    public static string QuoteIdentifier(string name) => "[" + name.Replace("]", "]]") + "]";

    public static string QuoteLiteral(string value) => "'" + value.Replace("'", "''") + "'";

    public const string ExistingExternalUserSql = """
        SELECT type_desc,CONVERT(uniqueidentifier,sid)
        FROM sys.database_principals
        WHERE name=@name;
        """;

    public const string CreateExternalUserSql = """
        IF DATABASE_PRINCIPAL_ID(@name) IS NULL
        BEGIN
            DECLARE @binarySid varbinary(16)=CONVERT(varbinary(16),CAST(@clientId AS uniqueidentifier));
            DECLARE @sql nvarchar(max)=N'CREATE USER ' + @quotedName + N' WITH SID = 0x' +
                CONVERT(varchar(32),@binarySid,2) + N', TYPE = E;';
            EXEC(@sql);
        END;
        """;

    public static string GrantsSql(RuntimeSqlRole role, string principal)
    {
        var user = QuoteIdentifier(principal);
        return role switch
        {
            RuntimeSqlRole.Public => $"""
                GRANT SELECT ON OBJECT::dbo.Events TO {user};
                GRANT SELECT ON OBJECT::dbo.Promos TO {user};
                GRANT SELECT ON OBJECT::dbo.Posts TO {user};
                REVOKE INSERT ON OBJECT::dbo.Posts FROM {user};
                REVOKE INSERT ON OBJECT::dbo.ModerationActions FROM {user};
                """,
            RuntimeSqlRole.Submission => $"""
                GRANT SELECT ON OBJECT::dbo.Events TO {user};
                GRANT SELECT, INSERT ON OBJECT::dbo.Posts TO {user};
                GRANT INSERT ON OBJECT::dbo.ModerationActions TO {user};
                """,
            RuntimeSqlRole.Admin => $"""
                GRANT SELECT ON OBJECT::dbo.__EFMigrationsHistory TO {user};
                GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.Events TO {user};
                GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.Posts TO {user};
                GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.ModerationActions TO {user};
                GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.ConnectorDailyUsage TO {user};
                GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.ProviderCredentials TO {user};
                GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.BlockedAuthors TO {user};
                GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.ConnectorCheckpoints TO {user};
                GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.StaffMembers TO {user};
                GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.Promos TO {user};
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(role))
        };
    }

    public static string DeploymentGrantsSql(string principal, IEnumerable<string> runtimePrincipals)
    {
        var user = QuoteIdentifier(principal);
        var statements = new List<string>
        {
            $"GRANT VIEW DEFINITION TO {user};",
            $"GRANT ALTER ANY USER TO {user};",
            $"GRANT CONTROL ON SCHEMA::dbo TO {user};"
        };
        statements.AddRange(runtimePrincipals.Select(runtime => $"GRANT IMPERSONATE ON USER::{QuoteIdentifier(runtime)} TO {user};"));
        return string.Join("\n", statements);
    }

    public static string DeploymentPermissionChecksSql(string principal, IEnumerable<string> runtimePrincipals)
    {
        var checks = new List<string>
        {
            "HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION')",
            "HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','ALTER ANY USER')",
            "HAS_PERMS_BY_NAME('dbo','SCHEMA','CONTROL')",
            "IS_MEMBER('db_owner')"
        };
        checks.AddRange(runtimePrincipals.Select(runtime =>
            $"HAS_PERMS_BY_NAME({QuoteLiteral(runtime)},'USER','IMPERSONATE')"));
        return $"""
            EXECUTE AS USER = {QuoteLiteral(principal)};
            SELECT {string.Join(",\n       ", checks)};
            REVERT;
            """;
    }

    public static string PermissionChecksSql(string? impersonate = null)
    {
        const string checks = """
            SELECT HAS_PERMS_BY_NAME('dbo.Posts', 'OBJECT', 'INSERT'),
                   HAS_PERMS_BY_NAME('dbo.Posts', 'OBJECT', 'UPDATE'),
                   HAS_PERMS_BY_NAME('dbo.ProviderCredentials', 'OBJECT', 'SELECT'),
                   HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'CREATE TABLE'),
                   HAS_PERMS_BY_NAME('dbo.BlockedAuthors', 'OBJECT', 'SELECT'),
                   HAS_PERMS_BY_NAME('dbo.BlockedAuthors', 'OBJECT', 'INSERT'),
                   HAS_PERMS_BY_NAME('dbo.ConnectorCheckpoints', 'OBJECT', 'SELECT'),
                   HAS_PERMS_BY_NAME('dbo.ConnectorCheckpoints', 'OBJECT', 'INSERT'),
                   HAS_PERMS_BY_NAME('dbo.ConnectorCheckpoints', 'OBJECT', 'UPDATE'),
                   HAS_PERMS_BY_NAME('dbo.ModerationActions', 'OBJECT', 'INSERT'),
                   HAS_PERMS_BY_NAME('dbo.ModerationActions', 'OBJECT', 'SELECT'),
                   HAS_PERMS_BY_NAME('dbo.ModerationActions', 'OBJECT', 'UPDATE'),
                   HAS_PERMS_BY_NAME('dbo.ModerationActions', 'OBJECT', 'DELETE'),
                   HAS_PERMS_BY_NAME('dbo.StaffMembers', 'OBJECT', 'SELECT'),
                   HAS_PERMS_BY_NAME('dbo.StaffMembers', 'OBJECT', 'INSERT'),
                   HAS_PERMS_BY_NAME('dbo.StaffMembers', 'OBJECT', 'UPDATE'),
                   HAS_PERMS_BY_NAME('dbo.StaffMembers', 'OBJECT', 'DELETE'),
                   HAS_PERMS_BY_NAME('dbo.Promos', 'OBJECT', 'SELECT'),
                   HAS_PERMS_BY_NAME('dbo.Promos', 'OBJECT', 'INSERT'),
                   HAS_PERMS_BY_NAME('dbo.Promos', 'OBJECT', 'UPDATE'),
                   HAS_PERMS_BY_NAME('dbo.Promos', 'OBJECT', 'DELETE');
            """;
        return impersonate is null ? checks : $"""
            EXECUTE AS USER = {QuoteLiteral(impersonate)};
            {checks}
            REVERT;
            """;
    }

    public static bool[] ExpectedPermissions(RuntimeSqlRole role)
    {
        var canModerate = role == RuntimeSqlRole.Admin;
        var canSubmit = role is RuntimeSqlRole.Submission or RuntimeSqlRole.Admin;
        return
        [
            canSubmit, canModerate, canModerate, false, canModerate, canModerate,
            canModerate, canModerate, canModerate, canSubmit, canModerate, canModerate,
            canModerate, canModerate, canModerate, canModerate, canModerate,
            role != RuntimeSqlRole.Submission, canModerate, canModerate, canModerate
        ];
    }

    public static SqlConnectionStringBuilder PasswordConnection(string deploymentConnection, RuntimeSqlRole role, string password) =>
        new(deploymentConnection)
        {
            Authentication = SqlAuthenticationMethod.SqlPassword,
            IntegratedSecurity = false,
            UserID = PasswordUser(role),
            Password = password
        };

    public static SqlConnection DeploymentConnection(string connectionString, string? accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return new SqlConnection(connectionString);
        }
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            Authentication = SqlAuthenticationMethod.NotSpecified,
            IntegratedSecurity = false,
            UserID = "",
            Password = ""
        };
        return new SqlConnection(builder.ConnectionString) { AccessToken = accessToken };
    }
}
