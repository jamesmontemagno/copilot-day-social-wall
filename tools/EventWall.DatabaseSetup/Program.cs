using EventWall.Api.Data;
using EventWall.Api.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var resetDemo = args.SequenceEqual(
    ["--reset-demo", "--confirm-demo-reset"],
    StringComparer.Ordinal);
var validateDemoTarget = args.SequenceEqual(["--validate-demo-target"], StringComparer.Ordinal);
var bootstrapDeployment = args.SequenceEqual(["--bootstrap-deployment-identity"], StringComparer.Ordinal);
if (args.Length > 0 && !resetDemo && !validateDemoTarget && !bootstrapDeployment)
{
    throw new InvalidOperationException("Usage: EventWall.DatabaseSetup [--validate-demo-target | --bootstrap-deployment-identity | --reset-demo --confirm-demo-reset]");
}

var connectionString = Required("EVENTWALL_DEPLOYMENT_SQL");
var deploymentAccessToken = Environment.GetEnvironmentVariable("EVENTWALL_DEPLOYMENT_SQL_ACCESS_TOKEN");
if (resetDemo || validateDemoTarget)
{
    DatabasePurpose.EnsureDemoConnectionString(connectionString);
}
if (validateDemoTarget)
{
    Console.WriteLine($"Configured database target is '{DatabasePurpose.DemoDatabaseName}'.");
    return;
}
if (bootstrapDeployment)
{
    var deploymentIdentity = RuntimeDatabaseAccess.ReadDeploymentIdentity(Environment.GetEnvironmentVariable);
    var runtimeIdentities = RuntimeDatabaseAccess.Roles
        .Select(role => RuntimeDatabaseAccess.ReadIdentity(role, Environment.GetEnvironmentVariable))
        .ToArray();
    if (runtimeIdentities.Any(identity => identity.Name.Equals(deploymentIdentity.Name, StringComparison.OrdinalIgnoreCase) ||
            identity.ClientId == deploymentIdentity.ClientId))
    {
        throw new InvalidOperationException("The deployment SQL identity must be distinct from every runtime identity.");
    }
    await using var bootstrapConnection = RuntimeDatabaseAccess.DeploymentConnection(connectionString, deploymentAccessToken);
    await bootstrapConnection.OpenAsync();
    await using var bootstrapTransaction = (SqlTransaction)await bootstrapConnection.BeginTransactionAsync();
    foreach (var runtimeIdentity in runtimeIdentities)
    {
        await VerifyExternalUser(bootstrapConnection, bootstrapTransaction, runtimeIdentity, requireExisting: true);
    }
    await EnsureExternalUser(bootstrapConnection, bootstrapTransaction, deploymentIdentity);
    await using var grants = bootstrapConnection.CreateCommand();
    grants.Transaction = bootstrapTransaction;
    grants.CommandText = RuntimeDatabaseAccess.DeploymentGrantsSql(deploymentIdentity.Name, runtimeIdentities.Select(identity => identity.Name));
    await grants.ExecuteNonQueryAsync();
    await bootstrapTransaction.CommitAsync();
    await VerifyDeploymentPermissions(bootstrapConnection, null, deploymentIdentity, runtimeIdentities);
    Console.WriteLine($"Deployment SQL identity '{deploymentIdentity.Name}' configured with schema and user-management permissions.");
    return;
}
var accessMode = RuntimeDatabaseAccess.ParseMode(Environment.GetEnvironmentVariable("EVENTWALL_SQL_AUTH_MODE"));
var passwords = accessMode == RuntimeSqlAccessMode.Entra
    ? new Dictionary<RuntimeSqlRole, string>()
    : RuntimeDatabaseAccess.Roles.ToDictionary(role => role,
        role => Required(RuntimeDatabaseAccess.PasswordVariable(role)));
var identities = accessMode == RuntimeSqlAccessMode.Sql
    ? new Dictionary<RuntimeSqlRole, RuntimeSqlIdentity>()
    : RuntimeDatabaseAccess.Roles.ToDictionary(role => role,
        role => RuntimeDatabaseAccess.ReadIdentity(role, Environment.GetEnvironmentVariable));
if (identities.Values.Select(identity => identity.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != identities.Count ||
    identities.Values.Select(identity => identity.ClientId).Distinct().Count() != identities.Count)
{
    throw new InvalidOperationException("Each runtime SQL identity must have a distinct principal name and client ID.");
}
var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
await using var migrationConnection = RuntimeDatabaseAccess.DeploymentConnection(connectionString, deploymentAccessToken);
var options = new DbContextOptionsBuilder<EventWallDbContext>()
    .UseSqlServer(migrationConnection, contextOwnsConnection: false).Options;
await using (var database = new EventWallDbContext(options))
{
    await database.Database.MigrateAsync();
    await EventSeeder.SeedAsync(database, configuration);
    if (resetDemo)
    {
        var result = await DemoDatabaseReset.ResetAsync(database, DateTime.UtcNow, CancellationToken.None);
        Console.WriteLine(
            $"Demo reset complete: removed {result.PostsRemoved} posts, {result.ModerationActionsRemoved} moderation actions, and {result.BlockedAuthorsRemoved} blocked authors; fictional fixtures were reseeded.");
    }
}

await using var connection = RuntimeDatabaseAccess.DeploymentConnection(connectionString, deploymentAccessToken);
await connection.OpenAsync();
await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
foreach (var (role, password) in passwords)
{
    var user = RuntimeDatabaseAccess.PasswordUser(role);
    await using var command = connection.CreateCommand();
    command.Transaction = transaction;
    command.CommandText = $"""
        IF DATABASE_PRINCIPAL_ID(N'{user}') IS NULL
            CREATE USER {RuntimeDatabaseAccess.QuoteIdentifier(user)} WITH PASSWORD = {RuntimeDatabaseAccess.QuoteLiteral(password)};
        ELSE
            ALTER USER {RuntimeDatabaseAccess.QuoteIdentifier(user)} WITH PASSWORD = {RuntimeDatabaseAccess.QuoteLiteral(password)};
        """;
    await command.ExecuteNonQueryAsync();
}

foreach (var identity in identities.Values)
{
    await EnsureExternalUser(connection, transaction, identity);
}

foreach (var role in RuntimeDatabaseAccess.Roles)
{
    if (passwords.ContainsKey(role))
    {
        await using var grants = connection.CreateCommand();
        grants.Transaction = transaction;
        grants.CommandText = RuntimeDatabaseAccess.GrantsSql(role, RuntimeDatabaseAccess.PasswordUser(role));
        await grants.ExecuteNonQueryAsync();
    }
    if (identities.TryGetValue(role, out var identity))
    {
        await using var grants = connection.CreateCommand();
        grants.Transaction = transaction;
        grants.CommandText = RuntimeDatabaseAccess.GrantsSql(role, identity.Name);
        await grants.ExecuteNonQueryAsync();
    }
}
await transaction.CommitAsync();
Console.WriteLine($"Schema initialized; runtime database access configured in {accessMode.ToString().ToLowerInvariant()} mode.");

foreach (var (role, password) in passwords)
{
    var runtime = RuntimeDatabaseAccess.PasswordConnection(connectionString, role, password);
    await using var runtimeConnection = new SqlConnection(runtime.ConnectionString);
    await runtimeConnection.OpenAsync();
    await VerifyPermissions(runtimeConnection, role);
}
foreach (var (role, identity) in identities)
{
    await VerifyPermissions(connection, role, identity.Name);
}
Console.WriteLine("Verified runtime privileges: public is read-only, submission can append questions, only admin can moderate. None can create tables.");

static async Task VerifyExternalUser(SqlConnection connection, SqlTransaction transaction, RuntimeSqlIdentity identity, bool requireExisting = false)
{
    await using var existing = connection.CreateCommand();
    existing.Transaction = transaction;
    existing.CommandText = RuntimeDatabaseAccess.ExistingExternalUserSql;
    existing.Parameters.AddWithValue("@name", identity.Name);
    await using var reader = await existing.ExecuteReaderAsync();
    var found = await reader.ReadAsync();
    if (found && (reader.GetString(0) != "EXTERNAL_USER" || reader.IsDBNull(1) || reader.GetGuid(1) != identity.ClientId))
    {
        throw new InvalidOperationException($"Existing SQL principal '{identity.Name}' does not match its managed identity client ID. Use a distinct principal name or approve cleanup of the old user.");
    }
    if (requireExisting && !found)
    {
        throw new InvalidOperationException($"Runtime SQL principal '{identity.Name}' must exist before bootstrapping the deployment identity.");
    }
}

static async Task EnsureExternalUser(SqlConnection connection, SqlTransaction transaction, RuntimeSqlIdentity identity)
{
    await VerifyExternalUser(connection, transaction, identity);
    await using var create = connection.CreateCommand();
    create.Transaction = transaction;
    create.CommandText = RuntimeDatabaseAccess.CreateExternalUserSql;
    create.Parameters.AddWithValue("@name", identity.Name);
    create.Parameters.AddWithValue("@quotedName", RuntimeDatabaseAccess.QuoteIdentifier(identity.Name));
    create.Parameters.AddWithValue("@clientId", identity.ClientId.ToString());
    await create.ExecuteNonQueryAsync();
}

static async Task VerifyPermissions(SqlConnection connection, RuntimeSqlRole role, string? impersonate = null)
{
    await using var check = connection.CreateCommand();
    check.CommandText = RuntimeDatabaseAccess.PermissionChecksSql(impersonate);
    await using var reader = await check.ExecuteReaderAsync();
    if (!await reader.ReadAsync())
    {
        throw new InvalidOperationException($"Could not verify runtime database privileges for {impersonate ?? RuntimeDatabaseAccess.PasswordUser(role)}.");
    }
    var expected = RuntimeDatabaseAccess.ExpectedPermissions(role);
    if (expected.Where((allowed, index) => (reader.IsDBNull(index) ? 0 : reader.GetInt32(index)) != (allowed ? 1 : 0)).Any())
    {
        throw new InvalidOperationException($"Unexpected runtime database privileges for {impersonate ?? RuntimeDatabaseAccess.PasswordUser(role)}.");
    }
}

static async Task VerifyDeploymentPermissions(SqlConnection connection, SqlTransaction? transaction, RuntimeSqlIdentity deploymentIdentity,
    IReadOnlyList<RuntimeSqlIdentity> runtimeIdentities)
{
    await using var command = connection.CreateCommand();
    command.Transaction = transaction;
    command.CommandText = RuntimeDatabaseAccess.DeploymentPermissionChecksSql(deploymentIdentity.Name, runtimeIdentities.Select(identity => identity.Name));
    await using var reader = await command.ExecuteReaderAsync();
    if (!await reader.ReadAsync())
    {
        throw new InvalidOperationException("Could not verify deployment SQL permissions.");
    }
    var expected = new[] { 1, 1, 1, 0 }.Concat(runtimeIdentities.Select(_ => 1)).ToArray();
    for (var index = 0; index < expected.Length; index++)
    {
        if (reader.IsDBNull(index) || reader.GetInt32(index) != expected[index])
        {
            throw new InvalidOperationException("Unexpected deployment SQL permissions.");
        }
    }
}

static string Required(string name) =>
    Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} in the deployment process environment.");
