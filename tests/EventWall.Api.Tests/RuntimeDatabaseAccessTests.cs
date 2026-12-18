using EventWall.Api.Data;
using Microsoft.Data.SqlClient;

namespace EventWall.Api.Tests;

public sealed class RuntimeDatabaseAccessTests
{
    [Theory]
    [InlineData(null, RuntimeSqlAccessMode.Sql)]
    [InlineData(" SQL ", RuntimeSqlAccessMode.Sql)]
    [InlineData("Entra", RuntimeSqlAccessMode.Entra)]
    [InlineData("transition", RuntimeSqlAccessMode.Transition)]
    public void Parses_runtime_authentication_modes(string? value, RuntimeSqlAccessMode expected) =>
        Assert.Equal(expected, RuntimeDatabaseAccess.ParseMode(value));

    [Fact]
    public void Rejects_unknown_authentication_mode() =>
        Assert.Throws<InvalidOperationException>(() => RuntimeDatabaseAccess.ParseMode("passwordless"));

    [Fact]
    public void Reads_and_validates_managed_identity_principals()
    {
        var clientId = Guid.NewGuid();
        var values = new Dictionary<string, string>
        {
            [RuntimeDatabaseAccess.IdentityNameVariable(RuntimeSqlRole.Public)] = "copilotday-qa-stage",
            [RuntimeDatabaseAccess.IdentityClientIdVariable(RuntimeSqlRole.Public)] = clientId.ToString()
        };

        var identity = RuntimeDatabaseAccess.ReadIdentity(RuntimeSqlRole.Public, values.GetValueOrDefault);

        Assert.Equal("copilotday-qa-stage", identity.Name);
        Assert.Equal(clientId, identity.ClientId);
        values[RuntimeDatabaseAccess.IdentityNameVariable(RuntimeSqlRole.Public)] = "eventwall_public";
        Assert.Throws<InvalidOperationException>(() => RuntimeDatabaseAccess.ReadIdentity(RuntimeSqlRole.Public, values.GetValueOrDefault));
        values[RuntimeDatabaseAccess.IdentityNameVariable(RuntimeSqlRole.Public)] = "eventwall_admin";
        Assert.Throws<InvalidOperationException>(() => RuntimeDatabaseAccess.ReadIdentity(RuntimeSqlRole.Public, values.GetValueOrDefault));
        values[RuntimeDatabaseAccess.IdentityNameVariable(RuntimeSqlRole.Public)] = "copilotday-qa-stage";
        values[RuntimeDatabaseAccess.IdentityClientIdVariable(RuntimeSqlRole.Public)] = Guid.Empty.ToString();
        Assert.Throws<InvalidOperationException>(() => RuntimeDatabaseAccess.ReadIdentity(RuntimeSqlRole.Public, values.GetValueOrDefault));
        values.Remove(RuntimeDatabaseAccess.IdentityClientIdVariable(RuntimeSqlRole.Public));
        values["EVENTWALL_PUBLIC_SQL_PRINCIPAL_ID"] = Guid.NewGuid().ToString();
        Assert.Throws<InvalidOperationException>(() => RuntimeDatabaseAccess.ReadIdentity(RuntimeSqlRole.Public, values.GetValueOrDefault));
    }

    [Fact]
    public void Grants_match_role_boundaries_and_quote_principals()
    {
        const string principal = "app]name";
        var publicGrants = RuntimeDatabaseAccess.GrantsSql(RuntimeSqlRole.Public, principal);
        var submissionGrants = RuntimeDatabaseAccess.GrantsSql(RuntimeSqlRole.Submission, principal);
        var adminGrants = RuntimeDatabaseAccess.GrantsSql(RuntimeSqlRole.Admin, principal);

        Assert.Contains("GRANT SELECT ON OBJECT::dbo.Posts TO [app]]name]", publicGrants);
        Assert.Contains("REVOKE INSERT ON OBJECT::dbo.Posts FROM [app]]name]", publicGrants);
        Assert.DoesNotContain("ProviderCredentials", publicGrants);
        Assert.Contains("GRANT SELECT, INSERT ON OBJECT::dbo.Posts TO [app]]name]", submissionGrants);
        Assert.DoesNotContain("UPDATE", submissionGrants);
        Assert.Contains("GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.ProviderCredentials TO [app]]name]", adminGrants);
        Assert.Contains("GRANT SELECT ON OBJECT::dbo.__EFMigrationsHistory TO [app]]name]", adminGrants);
    }

    [Fact]
    public void External_users_use_object_ids_and_effective_checks_impersonate_safely()
    {
        Assert.Contains("CAST(@clientId AS uniqueidentifier)", RuntimeDatabaseAccess.CreateExternalUserSql);
        Assert.Contains("TYPE = E", RuntimeDatabaseAccess.CreateExternalUserSql);
        Assert.Contains("EXECUTE AS USER = 'app''name';", RuntimeDatabaseAccess.PermissionChecksSql("app'name"));
        Assert.Contains("REVERT;", RuntimeDatabaseAccess.PermissionChecksSql("app'name"));
        Assert.DoesNotContain("EXECUTE AS", RuntimeDatabaseAccess.PermissionChecksSql());
    }

    [Fact]
    public void Deployment_identity_gets_schema_and_user_management_without_db_owner()
    {
        var clientId = Guid.NewGuid();
        var values = new Dictionary<string, string>
        {
            ["EVENTWALL_DEPLOYMENT_SQL_PRINCIPAL_NAME"] = "copilotday-qa-github",
            ["EVENTWALL_DEPLOYMENT_SQL_CLIENT_ID"] = clientId.ToString()
        };
        var identity = RuntimeDatabaseAccess.ReadDeploymentIdentity(values.GetValueOrDefault);
        var grants = RuntimeDatabaseAccess.DeploymentGrantsSql(identity.Name, ["copilotday-qa-stage", "copilotday-admin"]);

        Assert.Equal(clientId, identity.ClientId);
        Assert.Contains("GRANT VIEW DEFINITION TO [copilotday-qa-github]", grants);
        Assert.Contains("GRANT ALTER ANY USER TO [copilotday-qa-github]", grants);
        Assert.Contains("GRANT CONTROL ON SCHEMA::dbo TO [copilotday-qa-github]", grants);
        Assert.Contains("GRANT IMPERSONATE ON USER::[copilotday-qa-stage] TO [copilotday-qa-github]", grants);
        Assert.DoesNotContain("db_owner", grants);
        var checks = RuntimeDatabaseAccess.DeploymentPermissionChecksSql(identity.Name, ["copilotday-qa-stage"]);
        Assert.Contains("EXECUTE AS USER = 'copilotday-qa-github'", checks);
        Assert.Contains("HAS_PERMS_BY_NAME('copilotday-qa-stage','USER','IMPERSONATE')", checks);
        Assert.Contains("IS_MEMBER('db_owner')", checks);
    }

    [Fact]
    public void Password_verification_overrides_deployment_authentication_without_changing_target()
    {
        var connection = RuntimeDatabaseAccess.PasswordConnection(
            "Server=tcp:example.database.windows.net,1433;Initial Catalog=EventWallStaging;Authentication=Active Directory Default;Encrypt=True;TrustServerCertificate=False;",
            RuntimeSqlRole.Submission,
            "test-only");

        Assert.Equal(SqlAuthenticationMethod.SqlPassword, connection.Authentication);
        Assert.Equal("eventwall_submission", connection.UserID);
        Assert.Equal("test-only", connection.Password);
        Assert.Equal("EventWallStaging", connection.InitialCatalog);
        Assert.False(connection.IntegratedSecurity);
    }

    [Fact]
    public void Deployment_access_token_overrides_password_authentication_without_exposing_it_in_the_connection_string()
    {
        var connection = RuntimeDatabaseAccess.DeploymentConnection(
            "Server=example;Database=EventWallStaging;User ID=deployment;Password=test-only;Encrypt=True;",
            "test-token");

        Assert.Equal("test-token", connection.AccessToken);
        Assert.DoesNotContain("test-token", connection.ConnectionString);
        Assert.DoesNotContain("test-only", connection.ConnectionString);
        Assert.Equal(SqlAuthenticationMethod.NotSpecified, new SqlConnectionStringBuilder(connection.ConnectionString).Authentication);
    }
}
