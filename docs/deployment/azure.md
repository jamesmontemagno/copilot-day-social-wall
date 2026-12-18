# Deploy to Azure

This is the supported hosted baseline: a Linux App Service plan, three apps per
environment, and Azure SQL. You own the subscription, domains, credentials,
provider approvals, ongoing costs, and operational procedures.

::: warning No automatic provisioning
Cloning or pushing this repository does not deploy anything. Infrastructure,
database initialization, and GitHub deployment identity setup are separate
operator steps. Never point a first-run script at an existing event database.
:::

## 1. Prerequisites and design

- An Azure subscription with permission to create resources in a dedicated resource group.
- Azure CLI with Bicep support, .NET 10 SDK, a [supported Node.js version](../getting-started.md#requirements), and PowerShell 7.
- A GitHub account/repository able to use Actions and environment required reviewers
  for production promotion. Some private-repository plans do not support that gate.
- A globally unique, lowercase app prefix of 3-20 characters (letters, digits,
  internal hyphens). Check App Service/SQL naming and regional availability.

The default template provisions:

| Resource | Name |
| --- | --- |
| One shared Linux B1 plan, one instance | `<prefix>-plan` |
| Production wall / admin / questions | `<prefix>-app`, `<prefix>-admin`, `<prefix>-submit` |
| Staging wall / admin / questions | `<prefix>-stage`, `<prefix>-admin-stage`, `<prefix>-submit-stage` |
| Optional Copilot Day questions site | `<prefix>-submit-copilotday` (staging database, role-restricted account) |
| SQL server | `<prefix>-sql` |
| Separate Basic databases | `EventWallProd`, `EventWallStaging` |

Both environments share the plan and SQL server, not a database or credentials.
This keeps costs down but does not isolate compute contention. B1 and Basic SQL
are starting points, not a capacity guarantee. Review [scale/cost guidance](../operations/scaling.md).
When provisioned, the separate Copilot Day questions app hostname is returned as
the Bicep output `copilotDayQuestionsUrl`. Enabling this app also makes staging
Public and Admin link to it automatically unless `stagingSubmissionUrl` supplies
a custom questions hostname.

## 2. Prepare protected parameters

`infra/main.bicepparam` reads values from your process environment. It contains no
secrets. Set:

```powershell
$subscription = 'your-subscription-id'
$resourceGroup = 'rg-my-event-wall'
$location = 'eastus2'
$env:EVENTWALL_APP_NAME = 'your-unique-event-wall'
$env:SQL_ADMIN_LOGIN = 'eventwall_deployment'
$env:EVENT_SLUG = 'my-event'
$env:EVENT_NAME = 'My Event'
$env:EVENT_HASHTAG = '#myevent'
$env:EVENT_THEME = 'copilotday'
$env:EVENT_STARTS_AT_UTC = ''
$env:EVENT_ENDS_AT_UTC = ''
$env:INCLUDE_COPILOTDAY_QUESTIONS = 'true'
```

For the Copilot Day staging cutover:

```powershell
$env:EVENT_SLUG = 'copilotday'
$env:EVENT_NAME = 'GitHub Copilot Day'
$env:EVENT_HASHTAG = '#GitHubCopilotDay'
$env:EVENT_THEME = 'copilotday'
$env:EVENT_STARTS_AT_UTC = '2026-12-15T16:00:00Z'
$env:EVENT_ENDS_AT_UTC = '2026-12-15T20:00:00Z'
$env:EVENT_COLLECTION_LEAD_DAYS = '14'
$env:EVENT_COLLECTION_TRAIL_DAYS = '7'
$env:INCLUDE_COPILOTDAY_QUESTIONS = 'true'
$env:INCLUDE_STAGING_SUBMISSION = 'false'
```

Provision this shape with `infra\main.staging.bicepparam`. It sets
`stagingOnly=true`, passes no production secrets, and creates no
production database.

`Event__Theme` supports `community` and `copilotday`; the parameter file defaults
to `copilotday`. For GitHub Copilot Day, set `EVENT_THEME=copilotday`,
`EVENT_NAME='GitHub Copilot Day'`, `EVENT_HASHTAG='#GitHubCopilotDay'`,
`EVENT_STARTS_AT_UTC='2026-12-15T16:00:00Z'`, and
`EVENT_ENDS_AT_UTC='2026-12-15T20:00:00Z'`. The collection lead and trail
default to seven days. Preserve the existing `EVENT_SLUG` when reusing its
database; changing it requires a separately provisioned database.

Provide the following values from your password manager or secret store. Use
different random values for **every** entry; staff passcodes need at least 12
characters. SQL passwords must satisfy Azure SQL password requirements.
SQL passwords are only needed for `sql` or `transition` runtime authentication;
an Entra-only deployment does not need them. Azure cannot reveal an existing SQL
administrator password; reset it only if a password-based recovery path is required.

```text
SQL_ADMIN_PASSWORD
PRODUCTION_STAFF_PASSCODE
PRODUCTION_PUBLIC_SQL_PASSWORD
PRODUCTION_SUBMISSION_SQL_PASSWORD
PRODUCTION_ADMIN_SQL_PASSWORD
STAGING_STAFF_PASSCODE
STAGING_PUBLIC_SQL_PASSWORD
STAGING_SUBMISSION_SQL_PASSWORD
STAGING_ADMIN_SQL_PASSWORD
```

For an interactive PowerShell session, read a value without putting the literal
secret into shell history:

```powershell
$secret = Read-Host 'SQL administrator password' -AsSecureString
$env:SQL_ADMIN_PASSWORD = [System.Net.NetworkCredential]::new('', $secret).Password
```

Repeat for the other named variables or inject them from your secret manager.
Process environment values are still accessible to that process and privileged
local users. Do not print them, commit them, or leave them in shared terminals.
Save them in your secret manager for database initialization and future redeployments.

For custom parameters, copy the parameter file to an ignored
`infra/main.local.bicepparam`. Keep secrets as `readEnvironmentVariable` references.

For managed-identity SQL access, configure:

| Variable | Value |
| --- | --- |
| `SQL_ENTRA_ADMIN_OBJECT_ID` | Entra security-group, user, or application object ID |
| `SQL_ENTRA_ADMIN_LOGIN` | Display name for the SQL administrator |
| `SQL_ENTRA_ADMIN_PRINCIPAL_TYPE` | `Group` (recommended), `User`, or `Application` |
| `SQL_ENTRA_ADMIN_TENANT_ID` | Optional explicit tenant ID; defaults to the deployment tenant |
| `SQL_ENTRA_ONLY_AUTHENTICATION` | `false` during rollout; `true` only after every app and deployment identity works with Entra |
| `SQL_RUNTIME_AUTHENTICATION` | `sql` (default) or `entra` |
| `PUBLIC_SQL_AUTHENTICATION`, `SUBMISSION_SQL_AUTHENTICATION`, `ADMIN_SQL_AUTHENTICATION` | Optional per-role override for staged rollout; empty inherits the global mode |

When an existing staging Admin lives in another region, set
`STAGING_ADMIN_APP_NAME`, `STAGING_ADMIN_LOCATION`, and `STAGING_ADMIN_PLAN_ID`
to its current name, region, and existing App Service plan resource ID. Set
`INCLUDE_STAGING_ADMIN=false` only when that app is managed separately. This avoids
recreating a deleted generated Admin app when reapplying Bicep.

## 3. Provision resources

```powershell
az login
az group create --subscription $subscription --name $resourceGroup --location $location
az deployment group what-if --subscription $subscription --resource-group $resourceGroup --parameters infra\main.bicepparam
az deployment group create --subscription $subscription --resource-group $resourceGroup --parameters infra\main.bicepparam
```

Review the what-if and estimated charges before creating resources. Templates set
HTTPS-only, disable FTP, enable persistent App Service storage, and enable WebSockets,
Always On, and affinity for the Blazor question site. Staff login remains required
for every privileged operation.

The template also enables SQL Server auditing to a dedicated locally redundant
storage account. It records successful and failed database authentication and
completed batches, with 365-day audit retention. The SQL server's system-assigned
managed identity writes the logs; public blob access and storage-key access are
disabled. Audit storage costs are additional to the SQL and App Service resources.

If the SQL server's managed identity already has the Storage Blob Data
Contributor role on the audit storage account from a manual setup, set
`SQL_AUDIT_STORAGE_ROLE_ASSIGNMENT_NAME` to that assignment's GUID (the last
segment of its Azure resource ID) before running what-if or deploying. Keep
using that value on subsequent deployments to avoid a duplicate role assignment.

The SQL administrator credential is used only for a password-based provisioning
or rollback path. Apps receive separate role-specific database principals and
`Database__ApplyMigrations=false`. They will not be ready until those principals
and the schema are initialized below.

## 4. Configure SQL networking

The template's firewall initially denies every client. It never uses the broad
Azure-services rule `0.0.0.0`.

1. Get your deployment machine's current public IPv4 address from your network administrator.
2. Read **possible outbound IP addresses** for each App Service:

   ```powershell
   az webapp show --subscription $subscription --resource-group $resourceGroup --name "$($env:EVENTWALL_APP_NAME)-admin-stage" --query possibleOutboundIpAddresses --output tsv
   ```

3. Collect the unique addresses for all provisioned apps (seven when the optional
   Copilot Day questions app is enabled), plus the temporary deployment machine
   address. Set `EVENTWALL_SQL_IPS` to a JSON array, for example
   `["203.0.113.10","203.0.113.11"]` (documentation addresses; replace them).
4. Rerun the same deployment with that environment value.
5. After initializing both databases, remove your deployment machine address unless
   needed for continuing approved maintenance.

App outbound addresses can change after infrastructure changes; recheck after
changing tiers or moving apps. For a stronger boundary, design VNet integration
and SQL private endpoints separately. They are not provisioned by this baseline.

## 5. Initialize schema and restricted runtime accounts

Build the setup tool, then run it once per database using the SQL deployment
identity. Never use an app's runtime account to apply schema changes.

```powershell
dotnet build tools\EventWall.DatabaseSetup --configuration Release
```

For **staging**, set the process-only values:

| Variable | Value |
| --- | --- |
| `EVENTWALL_DEPLOYMENT_SQL` | Encrypted SQL connection to `<prefix>-sql.database.windows.net`, database `EventWallStaging`, deployment login/password |
| `EVENTWALL_PUBLIC_SQL_PASSWORD` | Same value as `STAGING_PUBLIC_SQL_PASSWORD` |
| `EVENTWALL_SUBMISSION_SQL_PASSWORD` | Same value as `STAGING_SUBMISSION_SQL_PASSWORD` |
| `EVENTWALL_ADMIN_SQL_PASSWORD` | Same value as `STAGING_ADMIN_SQL_PASSWORD` |
| `Event__Slug`, `Event__Name` | Same branding used in Bicep (`EVENT_SLUG` and `EVENT_NAME` are Bicep input names, not app settings) |

`EVENTWALL_SQL_AUTH_MODE` defaults to `sql` for compatibility. Use `transition`
to create both password users and managed-identity users while SQL authentication
remains enabled; it requires both sets of variables. Use `entra` when passwords
are no longer needed. For `entra` and `transition`, provide each role's distinct
principal name and managed-identity **client ID** (not object ID). Azure SQL uses
the client ID as the SID for service principals and managed identities:

```text
EVENTWALL_PUBLIC_SQL_PRINCIPAL_NAME
EVENTWALL_PUBLIC_SQL_CLIENT_ID
EVENTWALL_SUBMISSION_SQL_PRINCIPAL_NAME
EVENTWALL_SUBMISSION_SQL_CLIENT_ID
EVENTWALL_ADMIN_SQL_PRINCIPAL_NAME
EVENTWALL_ADMIN_SQL_CLIENT_ID
```

The deployment identity must be able to create users, grant the role permissions,
and impersonate each managed-identity database user for the effective-permission
check. Use an Entra SQL administrator or a dedicated deployment principal with
those narrowly scoped rights. The runtime apps themselves must not have DDL
permissions.

If a database user already exists with the same name but a different SID, the
setup tool fails rather than replacing it. Use a distinct principal name (for
example, append `-mi`) and approve any cleanup of the old user separately.

To bootstrap an existing federated GitHub deployment identity without granting
`db_owner`, run the following as an Entra SQL administrator after the runtime
identities exist:

```powershell
$env:EVENTWALL_DEPLOYMENT_SQL_PRINCIPAL_NAME = 'eventwall-deployment-mi'
$env:EVENTWALL_DEPLOYMENT_SQL_CLIENT_ID = '<managed-identity-client-id>'
dotnet run --project tools\EventWall.DatabaseSetup --configuration Release -- --bootstrap-deployment-identity
```

This grants database metadata visibility, `ALTER ANY USER`, control of the `dbo`
schema, and impersonation of the three runtime principals. It does not grant
runtime apps schema permissions or disable SQL authentication.

Example connection structure (supply a real secret securely; do not commit it):

```text
Server=tcp:<prefix>-sql.database.windows.net,1433;Initial Catalog=EventWallStaging;User ID=<deployment-login>;Password=<secret>;Encrypt=True;TrustServerCertificate=False;
```

For an Entra deployment identity, use
`Authentication=Active Directory Default` for an Azure CLI-authenticated operator,
or the approved federated workload-identity flow in CI. Do not add a client secret.

Use a SQL connection-string builder or properly quote passwords containing
semicolons/quotes. Assign the already-protected runtime values without printing them:

```powershell
$env:EVENTWALL_PUBLIC_SQL_PASSWORD = $env:STAGING_PUBLIC_SQL_PASSWORD
$env:EVENTWALL_SUBMISSION_SQL_PASSWORD = $env:STAGING_SUBMISSION_SQL_PASSWORD
$env:EVENTWALL_ADMIN_SQL_PASSWORD = $env:STAGING_ADMIN_SQL_PASSWORD
$env:Event__Slug = $env:EVENT_SLUG
$env:Event__Name = $env:EVENT_NAME
dotnet run --project tools\EventWall.DatabaseSetup --configuration Release
```

Repeat against **EventWallProd** with the corresponding **PRODUCTION** runtime
passwords. The tool applies migrations, seeds the event, creates/updates three
contained users, and verifies their permissions:

- `eventwall_public`: read-only wall data.
- `eventwall_submission`: read event/posts and append questions/audit entries.
- `eventwall_admin`: application data management, but no schema administration.

Fresh intake starts closed. Do not use any reset flags for initial provisioning or
normal upgrades. Clear deployment secrets from your process when finished.

## 6. Deploy matching application packages

Configure [GitHub OIDC and environments](github-actions.md), enable the manual
workflow, and run a staging-only release. The release builds three distinct ZIPs,
deploys Admin first, then Public and Submission, and checks anonymous readiness.

Verify staging using the [event-day checklist](../operations/event-day.md).
Before promotion, confirm production migrations/runtime grants are applied. Run
the release with production promotion enabled; it deploys and verifies staging
first, then waits for the protected production environment approval.

Do not grant runtime accounts schema permissions just to bypass a failed startup.
An interrupted deployment can leave roles on different revisions: redeploy the
same three artifacts after fixing the failure.

## 7. Domains, protection, and providers

- Assign separate hostnames, such as `wall.example.com`, `questions.example.com`,
  and `staff.example.com`; bind valid HTTPS certificates in App Service.
- Set `Public__SubmissionSiteUrl` on Public and Admin, and `Public__WallSiteUrl`
  on Admin. Or use Bicep's `productionWallUrl`, `productionSubmissionUrl`,
  `stagingWallUrl`, and `stagingSubmissionUrl` parameters. Bicep also sets the
  submission URL on the matching Submission app, so pages served from its
  generated hostname advertise the custom domain in canonical and social
  metadata. Both hostnames keep working; there is no redirect.
- Protect staging using your organization's access gateway/App Service
  authentication or IP restrictions before adding real data. The baseline does
  **not** make staging private. `robots.txt` and the `X-Robots-Tag` sent by
  Staging and every Admin deployment only discourage indexing.
- If staging authentication blocks the release's anonymous probes, adapt those
  probes to your approved authentication/access mechanism before enabling deployment.
- Configure [Turnstile](../platforms/turnstile.md) on Submission if needed.
- Configure [providers](../platforms/index.md) only on Admin; review policy and
  spending before enabling. Open intake in the staff console when ready.

::: warning Reapplying infrastructure
App settings and connection strings are declared by Bicep. Reapplying the template
can replace out-of-band portal settings, including provider credentials. Keep a
protected source of truth for your additional settings and reapply them after an
infrastructure change. Never export secrets into a tracked parameter file.
:::

## Optional template settings

- `includeStaging=true` is the recommended default.
- `includeCopilotDayQuestions=true` creates a fourth staging app,
  `<prefix>-submit-copilotday`, using `EventWallStaging`. Staging Public and
  Admin use this app's URL for their question links. Set
  `STAGING_SUBMISSION_URL=https://questions.example.com` before rerunning
  `infra\main.staging.bicepparam` once the custom domain is bound, or leave it
  empty to use the generated App Service hostname. Set
  `EVENT_REGISTRATION_URL` to show the question site's Register / Watch live link.
- `includeStagingSubmission=false` omits the generic staging Submission app.
  Use it only when `includeCopilotDayQuestions=true` so staging still has one
  attendee intake host.
- `stagingOnly=true` omits production apps; `includeProductionDatabase=false` also
  defers the production database. Pass `{}` for unused production secrets.
- `demoEnabled=true` simulates sources in staging only.
- `appServiceSku` changes the plan size but keeps capacity at one.
- `turnstileSiteKey` and secure `turnstileSecretKey` configure the challenge on
  both question apps. Use a widget allowing both hosts or configure them individually.
- `corsOrigins` is only for a separately hosted public wall; leave empty for the
  default same-origin deployment.
