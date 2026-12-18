@description('Azure region for the event wall resources.')
param location string = resourceGroup().location

@description('A globally unique prefix for the web app and SQL server.')
@minLength(3)
@maxLength(20)
param appName string

@description('SQL administrator login. Set for a new SQL-password deployment or to retain the existing login.')
param sqlAdministratorLogin string = ''

@secure()
@description('SQL administrator password. Omit when updating an existing server without rotating its password.')
param sqlAdministratorPassword string = ''

@description('Microsoft Entra SQL administrator object ID. Required before enabling Entra-only authentication.')
param sqlEntraAdministratorObjectId string = ''

@description('Microsoft Entra SQL administrator display name.')
param sqlEntraAdministratorLogin string = ''

@allowed(['Group', 'User', 'Application'])
param sqlEntraAdministratorPrincipalType string = 'Group'

@description('Optional explicit tenant ID for the Entra SQL administrator. Defaults to the deployment tenant.')
param sqlEntraAdministratorTenantId string = ''

@description('Disable SQL-password authentication on the logical SQL server. Configure an Entra administrator first.')
param sqlEntraOnlyAuthentication bool = false

@allowed(['sql', 'entra'])
@description('Default runtime SQL authentication. Use entra only after provisioning managed-identity database users.')
param sqlRuntimeAuthentication string = 'sql'

@allowed(['', 'sql', 'entra'])
param publicSqlAuthentication string = ''

@allowed(['', 'sql', 'entra'])
param submissionSqlAuthentication string = ''

@allowed(['', 'sql', 'entra'])
param adminSqlAuthentication string = ''

@secure()
@description('Production secrets: staffPasscode, publicSqlPassword, submissionSqlPassword, adminSqlPassword. Use distinct random values. Pass {} only with stagingOnly=true.')
param productionSecrets object

@secure()
@description('Staging secrets with the same keys as productionSecrets, but different values. Pass {} only when staging is not provisioned.')
param stagingSecrets object

@description('Single-event database identifier; do not change this on an existing event database.')
param eventSlug string = 'communityevent'

@description('Event display name and literal social search phrase.')
@minLength(1)
@maxLength(160)
param eventName string = 'Community Event'

@description('Social hashtag, including #. Used by X, Bluesky, and Mastodon collectors.')
param eventHashtag string = '#communityevent'

@description('Theme for event branding. Choose community or copilotday.')
@allowed(['community', 'copilotday'])
param eventTheme string = 'copilotday'

@description('Optional event start time in ISO 8601 UTC. Collection starts eventCollectionLeadDays earlier.')
param eventStartsAtUtc string = ''

@description('Optional event end time in ISO 8601 UTC. Collection ends eventCollectionTrailDays later.')
param eventEndsAtUtc string = ''

@description('Optional HTTPS registration or livestream URL. The question site shows Register before the start and Watch live until the end.')
param eventRegistrationUrl string = ''

@minValue(0)
@maxValue(365)
param eventCollectionLeadDays int = 7

@minValue(0)
@maxValue(365)
param eventCollectionTrailDays int = 7

@description('App Service size. Keep one instance until distributed state and collector ownership are implemented.')
@allowed(['B1', 'B2', 'B3', 'S1', 'S2', 'S3', 'P0v3', 'P1v3', 'P2v3'])
param appServiceSku string = 'B1'

@description('Optional custom HTTPS URLs. Empty values use the generated App Service hostnames.')
param productionWallUrl string = ''
param productionSubmissionUrl string = ''
param stagingWallUrl string = ''
param stagingSubmissionUrl string = ''

@description('Create separate staging web/database resources. Additional SQL charges apply.')
param includeStaging bool = true

@description('Add a dedicated Copilot Day questions app using the staging database.')
param includeCopilotDayQuestions bool = false

@description('Provision the generic staging Submission app. Disable when a dedicated themed questions app is the only attendee intake site.')
param includeStagingSubmission bool = true

@description('Provision the staging Admin app. Disable only when it is managed separately.')
param includeStagingAdmin bool = true

@description('Optional existing staging Admin app name. Defaults to the generated staging Admin name.')
param stagingAdminName string = ''

@description('Optional location for an existing staging Admin app in another region.')
param stagingAdminLocation string = ''

@description('Optional existing App Service plan resource ID for the staging Admin app.')
param stagingAdminPlanId string = ''

@description('Provision only the demo web apps; production web apps remain absent.')
param stagingOnly bool = false

@description('Provision the empty production database during a staging-only deployment. Set false only to defer it.')
param includeProductionDatabase bool = true

@description('Use simulated sources in staging only. Production is never simulated by this template.')
param demoEnabled bool = false

@description('SQL client IPv4 addresses allowed through the database firewall, including app outbound IPs. Empty denies all clients.')
param sqlAllowedIpAddresses array = []

@description('Optional GUID of the existing SQL audit storage role assignment. Leave empty for new assignments.')
param sqlAuditStorageRoleAssignmentName string = ''

@description('Explicit origins allowed to call the API from a static host.')
param corsOrigins array = []

@description('Optional Cloudflare Turnstile site key for the question sites. Leave empty to disable the challenge.')
param turnstileSiteKey string = ''

@secure()
@description('Cloudflare Turnstile secret key; required when turnstileSiteKey is set. Never commit this value.')
param turnstileSecretKey string = ''

var appServicePlanName = '${appName}-plan'
var webAppName = '${appName}-app'
var sqlServerName = '${appName}-sql'
var auditStorageAccountPrefix = replace(toLower(appName), '-', '')
var auditStorageAccountName = '${substring(auditStorageAccountPrefix, 0, min(length(auditStorageAccountPrefix), 19))}audit'
var blobStorageDataContributorRoleId = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
var productionDatabaseName = 'EventWallProd'
var stagingAppName = '${appName}-stage'
var demoDatabaseName = 'EventWallStaging'
var adminAppName = '${appName}-admin'
var stagingAdminAppName = empty(stagingAdminName) ? '${appName}-admin-stage' : stagingAdminName
var submissionAppName = '${appName}-submit'
var stagingSubmissionAppName = '${appName}-submit-stage'
var copilotDaySubmissionAppName = '${appName}-submit-copilotday'
var effectiveStagingSubmissionUrl = empty(stagingSubmissionUrl)
  ? 'https://${includeCopilotDayQuestions ? copilotDaySubmissionAppName : stagingSubmissionAppName}.azurewebsites.net'
  : stagingSubmissionUrl

resource appServicePlan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: appServicePlanName
  location: location
  kind: 'linux'
  sku: {
    name: appServiceSku
    capacity: 1
  }
  properties: {
    reserved: true
  }
}

resource sqlServer 'Microsoft.Sql/servers@2023-08-01' = {
  name: sqlServerName
  location: location
  identity: {
    type: 'SystemAssigned'
  }
  properties: union({
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }, empty(sqlAdministratorLogin) ? {} : {
    administratorLogin: sqlAdministratorLogin
  }, empty(sqlAdministratorPassword) ? {} : {
    administratorLoginPassword: sqlAdministratorPassword
  }, empty(sqlEntraAdministratorObjectId) && !sqlEntraOnlyAuthentication ? {} : {
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: sqlEntraAdministratorPrincipalType
      login: sqlEntraAdministratorLogin
      sid: sqlEntraAdministratorObjectId
      tenantId: empty(sqlEntraAdministratorTenantId) ? tenant().tenantId : sqlEntraAdministratorTenantId
      azureADOnlyAuthentication: sqlEntraOnlyAuthentication
    }
  })
}

resource auditStorage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: auditStorageAccountName
  location: location
  kind: 'StorageV2'
  sku: {
    name: 'Standard_LRS'
  }
  properties: {
    accessTier: 'Hot'
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }
}

resource auditStorageRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: empty(sqlAuditStorageRoleAssignmentName)
    ? guid(sqlServer.id, auditStorage.id, blobStorageDataContributorRoleId)
    : sqlAuditStorageRoleAssignmentName
  scope: auditStorage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', blobStorageDataContributorRoleId)
    principalId: sqlServer.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource sqlServerAudit 'Microsoft.Sql/servers/auditingSettings@2023-08-01' = {
  parent: sqlServer
  name: 'default'
  properties: {
    state: 'Enabled'
    storageEndpoint: 'https://${auditStorage.name}.blob.${environment().suffixes.storage}/'
    storageAccountSubscriptionId: subscription().subscriptionId
    isManagedIdentityInUse: true
    retentionDays: 365
    auditActionsAndGroups: [
      'SUCCESSFUL_DATABASE_AUTHENTICATION_GROUP'
      'FAILED_DATABASE_AUTHENTICATION_GROUP'
      'BATCH_COMPLETED_GROUP'
    ]
  }
  dependsOn: [
    auditStorageRoleAssignment
  ]
}

resource productionDatabase 'Microsoft.Sql/servers/databases@2023-08-01' = if (!stagingOnly || includeProductionDatabase) {
  parent: sqlServer
  name: productionDatabaseName
  location: location
  sku: {
    name: 'Basic'
    tier: 'Basic'
    capacity: 5
  }
  properties: {
    requestedBackupStorageRedundancy: 'Local'
    zoneRedundant: false
  }
}

resource demoDatabase 'Microsoft.Sql/servers/databases@2023-08-01' = if (includeStaging || stagingOnly || includeCopilotDayQuestions) {
  parent: sqlServer
  name: demoDatabaseName
  location: location
  sku: {
    name: 'Basic'
    tier: 'Basic'
    capacity: 5
  }
  properties: {
    requestedBackupStorageRedundancy: 'Local'
    zoneRedundant: false
  }
}

resource sqlFirewallRules 'Microsoft.Sql/servers/firewallRules@2023-08-01' = [for (address, index) in sqlAllowedIpAddresses: {
  parent: sqlServer
  name: 'AllowedClient-${index}'
  properties: {
    startIpAddress: address
    endIpAddress: address
  }
}]

var sharedAppSettings = [
  {
    name: 'Event__Slug'
    value: eventSlug
  }
  {
    name: 'Event__Name'
    value: eventName
  }
  {
    name: 'Event__QuestionHashtag'
    value: eventHashtag
  }
  {
    name: 'Event__StartsAtUtc'
    value: eventStartsAtUtc
  }
  {
    name: 'Event__EndsAtUtc'
    value: eventEndsAtUtc
  }
  {
    name: 'Event__RegistrationUrl'
    value: eventRegistrationUrl
  }
  {
    name: 'Event__CollectionLeadDays'
    value: string(eventCollectionLeadDays)
  }
  {
    name: 'Event__CollectionTrailDays'
    value: string(eventCollectionTrailDays)
  }
  {
    name: 'Database__Provider'
    value: 'SqlServer'
  }
  {
    name: 'Database__ApplyMigrations'
    value: 'false'
  }
  {
    name: 'WEBSITES_ENABLE_APP_SERVICE_STORAGE'
    value: 'true'
  }
]

var corsAppSettings = [for (origin, index) in corsOrigins: {
  name: 'Public__CorsOrigins__${index}'
  value: origin
}]

var publicSqlMode = empty(publicSqlAuthentication) ? sqlRuntimeAuthentication : publicSqlAuthentication
var submissionSqlMode = empty(submissionSqlAuthentication) ? sqlRuntimeAuthentication : submissionSqlAuthentication
var adminSqlMode = empty(adminSqlAuthentication) ? sqlRuntimeAuthentication : adminSqlAuthentication

var sites = concat(stagingOnly ? [] : [
  { name: webAppName, role: 'Public', staging: false, database: productionDatabaseName, databasePurpose: 'Production', theme: eventTheme }
  { name: adminAppName, role: 'Admin', staging: false, database: productionDatabaseName, databasePurpose: 'Production', theme: eventTheme }
  { name: submissionAppName, role: 'Submission', staging: false, database: productionDatabaseName, databasePurpose: 'Production', theme: eventTheme, publicUrl: productionSubmissionUrl }
], (includeStaging || stagingOnly) ? concat([
  { name: stagingAppName, role: 'Public', staging: true, database: demoDatabaseName, databasePurpose: 'Demo', theme: eventTheme }
], includeStagingAdmin ? [
  { name: stagingAdminAppName, role: 'Admin', staging: true, database: demoDatabaseName, databasePurpose: 'Demo', theme: eventTheme, location: stagingAdminLocation, serverFarmId: stagingAdminPlanId }
] : [], includeStagingSubmission ? [
  { name: stagingSubmissionAppName, role: 'Submission', staging: true, database: demoDatabaseName, databasePurpose: 'Demo', theme: eventTheme, publicUrl: includeCopilotDayQuestions ? '' : stagingSubmissionUrl }
] : []) : [], includeCopilotDayQuestions ? [
  { name: copilotDaySubmissionAppName, role: 'Submission', staging: true, database: demoDatabaseName, databasePurpose: 'Demo', theme: 'copilotday', publicUrl: stagingSubmissionUrl }
] : [])

resource webApps 'Microsoft.Web/sites@2023-12-01' = [for site in sites: {
  name: site.name
  location: empty(site.?location ?? '') ? location : (site.?location ?? location)
  kind: 'app,linux'
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: empty(site.?serverFarmId ?? '') ? appServicePlan.id : (site.?serverFarmId ?? appServicePlan.id)
    httpsOnly: true
    clientAffinityEnabled: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: true
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      http20Enabled: true
      webSocketsEnabled: site.role == 'Submission'
      ipSecurityRestrictionsDefaultAction: 'Allow'
      ipSecurityRestrictions: []
      // SCM remains independently authenticated by Azure/OIDC.
      scmIpSecurityRestrictionsUseMain: false
      scmIpSecurityRestrictionsDefaultAction: 'Allow'
      appSettings: concat(sharedAppSettings, [
        {
          name: 'ASPNETCORE_ENVIRONMENT'
          value: site.staging ? 'Staging' : 'Production'
        }
        {
          name: 'Deployment__Role'
          value: site.role
        }
        {
          name: 'Database__Purpose'
          value: site.databasePurpose
        }
        {
          name: 'Demo__Enabled'
          value: string(site.staging && demoEnabled)
        }
        {
          name: 'Event__Theme'
          value: site.theme
        }
        {
          name: 'Event__SubmissionsInitiallyOpen'
          value: 'false'
        }
      ], site.role == 'Admin' ? [
        {
          name: 'STAFF_PASSCODE'
          value: site.staging ? stagingSecrets.staffPasscode : productionSecrets.staffPasscode
        }
        {
          name: 'DATA_PROTECTION_KEY_PATH'
          value: '/home/data/eventwall-keys'
        }
        {
          name: 'Public__WallSiteUrl'
          value: site.staging
            ? (empty(stagingWallUrl) ? 'https://${stagingAppName}.azurewebsites.net' : stagingWallUrl)
            : (empty(productionWallUrl) ? 'https://${webAppName}.azurewebsites.net' : productionWallUrl)
        }
        {
          name: 'Public__SubmissionSiteUrl'
          value: site.staging
            ? effectiveStagingSubmissionUrl
            : (empty(productionSubmissionUrl) ? 'https://${submissionAppName}.azurewebsites.net' : productionSubmissionUrl)
        }
      ] : site.role == 'Submission' ? concat([
        {
          name: 'DATA_PROTECTION_KEY_PATH'
          value: '/home/data/eventwall-submission-keys'
        }
      ], empty(site.?publicUrl ?? '') ? [] : [
        {
          // The question site's own custom domain, used for canonical and social metadata.
          name: 'Public__SubmissionSiteUrl'
          value: site.publicUrl
        }
      ], empty(turnstileSiteKey) ? [] : [
        {
          name: 'Turnstile__SiteKey'
          value: turnstileSiteKey
        }
        {
          name: 'Turnstile__SecretKey'
          value: turnstileSecretKey
        }
        {
          name: 'Turnstile__Required'
          value: 'true'
        }
      ]) : concat(corsAppSettings, [
        {
          name: 'Public__SubmissionSiteUrl'
          value: site.staging
            ? effectiveStagingSubmissionUrl
            : (empty(productionSubmissionUrl) ? 'https://${submissionAppName}.azurewebsites.net' : productionSubmissionUrl)
        }
      ]))
      connectionStrings: [
        {
          name: 'EventWall'
          connectionString: (site.role == 'Public' ? publicSqlMode : site.role == 'Submission' ? submissionSqlMode : adminSqlMode) == 'entra'
            ? 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Initial Catalog=${site.database};Persist Security Info=False;Authentication=Active Directory Managed Identity;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;'
            : 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Initial Catalog=${site.database};Persist Security Info=False;User ID=eventwall_${toLower(site.role)};Password="${replace(site.staging ? stagingSecrets['${toLower(site.role)}SqlPassword'] : productionSecrets['${toLower(site.role)}SqlPassword'], '"', '""')}";MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;'
          type: 'SQLAzure'
        }
      ]
    }
  }
  dependsOn: [
    productionDatabase
    demoDatabase
  ]
}]

output appUrl string = stagingOnly ? '' : 'https://${webAppName}.azurewebsites.net'
output adminUrl string = stagingOnly ? '' : 'https://${adminAppName}.azurewebsites.net'
output stagingUrl string = (includeStaging || stagingOnly) ? 'https://${stagingAppName}.azurewebsites.net' : ''
output stagingAdminUrl string = (includeStaging || stagingOnly) ? 'https://${stagingAdminAppName}.azurewebsites.net' : ''
output submissionUrl string = stagingOnly ? '' : 'https://${submissionAppName}.azurewebsites.net'
output stagingSubmissionUrl string = (includeStaging || stagingOnly) && includeStagingSubmission ? 'https://${stagingSubmissionAppName}.azurewebsites.net' : ''
output copilotDayQuestionsUrl string = includeCopilotDayQuestions ? 'https://${copilotDaySubmissionAppName}.azurewebsites.net' : ''
output sqlServerHost string = sqlServer.properties.fullyQualifiedDomainName
