using './main.bicep'

param appName = readEnvironmentVariable('EVENTWALL_APP_NAME')
param sqlAdministratorLogin = readEnvironmentVariable('SQL_ADMIN_LOGIN', '')
param sqlAdministratorPassword = readEnvironmentVariable('SQL_ADMIN_PASSWORD', '')
param sqlEntraAdministratorObjectId = readEnvironmentVariable('SQL_ENTRA_ADMIN_OBJECT_ID', '')
param sqlEntraAdministratorLogin = readEnvironmentVariable('SQL_ENTRA_ADMIN_LOGIN', '')
param sqlEntraAdministratorPrincipalType = readEnvironmentVariable('SQL_ENTRA_ADMIN_PRINCIPAL_TYPE', 'Group')
param sqlEntraAdministratorTenantId = readEnvironmentVariable('SQL_ENTRA_ADMIN_TENANT_ID', '')
param sqlEntraOnlyAuthentication = readEnvironmentVariable('SQL_ENTRA_ONLY_AUTHENTICATION', 'false') == 'true'
param sqlRuntimeAuthentication = readEnvironmentVariable('SQL_RUNTIME_AUTHENTICATION', 'sql')
param publicSqlAuthentication = readEnvironmentVariable('PUBLIC_SQL_AUTHENTICATION', '')
param submissionSqlAuthentication = readEnvironmentVariable('SUBMISSION_SQL_AUTHENTICATION', '')
param adminSqlAuthentication = readEnvironmentVariable('ADMIN_SQL_AUTHENTICATION', '')
param eventSlug = readEnvironmentVariable('EVENT_SLUG', 'communityevent')
param eventName = readEnvironmentVariable('EVENT_NAME', 'Community Event')
param eventHashtag = readEnvironmentVariable('EVENT_HASHTAG', '#communityevent')
param eventTheme = readEnvironmentVariable('EVENT_THEME', 'copilotday')
param eventStartsAtUtc = readEnvironmentVariable('EVENT_STARTS_AT_UTC', '')
param eventEndsAtUtc = readEnvironmentVariable('EVENT_ENDS_AT_UTC', '')
param eventCollectionLeadDays = int(readEnvironmentVariable('EVENT_COLLECTION_LEAD_DAYS', '7'))
param eventCollectionTrailDays = int(readEnvironmentVariable('EVENT_COLLECTION_TRAIL_DAYS', '7'))
param includeCopilotDayQuestions = readEnvironmentVariable('INCLUDE_COPILOTDAY_QUESTIONS', 'true') == 'true'
param includeStagingSubmission = readEnvironmentVariable('INCLUDE_STAGING_SUBMISSION', 'true') == 'true'
param includeStagingAdmin = readEnvironmentVariable('INCLUDE_STAGING_ADMIN', 'true') == 'true'
param stagingAdminName = readEnvironmentVariable('STAGING_ADMIN_APP_NAME', '')
param stagingAdminLocation = readEnvironmentVariable('STAGING_ADMIN_LOCATION', '')
param stagingAdminPlanId = readEnvironmentVariable('STAGING_ADMIN_PLAN_ID', '')
param includeStaging = true
param productionSecrets = {
  staffPasscode: readEnvironmentVariable('PRODUCTION_STAFF_PASSCODE')
  publicSqlPassword: readEnvironmentVariable('PRODUCTION_PUBLIC_SQL_PASSWORD', '')
  submissionSqlPassword: readEnvironmentVariable('PRODUCTION_SUBMISSION_SQL_PASSWORD', '')
  adminSqlPassword: readEnvironmentVariable('PRODUCTION_ADMIN_SQL_PASSWORD', '')
}
param stagingSecrets = {
  staffPasscode: readEnvironmentVariable('STAGING_STAFF_PASSCODE')
  publicSqlPassword: readEnvironmentVariable('STAGING_PUBLIC_SQL_PASSWORD', '')
  submissionSqlPassword: readEnvironmentVariable('STAGING_SUBMISSION_SQL_PASSWORD', '')
  adminSqlPassword: readEnvironmentVariable('STAGING_ADMIN_SQL_PASSWORD', '')
}
param sqlAllowedIpAddresses = json(readEnvironmentVariable('EVENTWALL_SQL_IPS', '[]'))
param sqlAuditStorageRoleAssignmentName = readEnvironmentVariable('SQL_AUDIT_STORAGE_ROLE_ASSIGNMENT_NAME', '')
