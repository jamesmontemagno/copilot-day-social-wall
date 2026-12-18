import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { test } from 'node:test'

const workflow = readFileSync(new URL('../../.github/workflows/release-copilot-day-questions.yml', import.meta.url), 'utf8').replace(/\r\n/g, '\n')

test('Copilot Day questions release is manual, opt-in, and main-only', () => {
  assert.match(workflow, /^  workflow_dispatch:$/m)
  assert.equal(workflow.split("vars.ENABLE_AZURE_DEPLOYMENT == 'true' && github.ref == 'refs/heads/main'").length - 1, 2)
  assert.doesNotMatch(workflow, /^  production:$/m)
  assert.match(workflow, /^\s+name: staging$/m)
})

test('build publishes and verifies only the submission role', () => {
  assert.match(workflow, /dotnet publish src\/EventWall\.Api --configuration Release --output publish -p:EventWallSiteRole=submission/)
  assert.match(workflow, /node --test tools\/demo\/questions-client\.test\.mjs/)
  assert.match(workflow, /node tools\/demo\/verify-build\.mjs submission publish\/wwwroot/)
  assert.match(workflow, /name: eventwall-copilotday-questions/)
  assert.doesNotMatch(workflow, /VITE_SITE_ROLE|eventwall-(?:public|admin)\.zip/)
})

test('deployment targets the separate Copilot Day app with required question-site settings', () => {
  assert.match(workflow, /AZURE_WEBAPP_SUBMISSION_COPILOTDAY/)
  assert.match(workflow, /ASPNETCORE_ENVIRONMENT=Staging/)
  assert.match(workflow, /Database__Purpose=Demo/)
  assert.match(workflow, /Deployment__Role=Submission/)
  assert.match(workflow, /Event__Slug="\$\{\{ vars\.EVENTWALL_EVENT_SLUG \}\}"/)
  assert.match(workflow, /Event__Name="\$\{\{ vars\.EVENTWALL_EVENT_NAME \|\| 'GitHub Copilot Day' \}\}"/)
  assert.match(workflow, /Event__QuestionHashtag="\$\{\{ vars\.EVENTWALL_EVENT_HASHTAG \|\| '#GitHubCopilotDay' \}\}"/)
  assert.match(workflow, /Event__Theme=copilotday/)
  assert.match(workflow, /Event__StartsAtUtc="\$\{\{ vars\.EVENTWALL_EVENT_STARTS_AT_UTC \}\}"/)
  assert.match(workflow, /Event__EndsAtUtc="\$\{\{ vars\.EVENTWALL_EVENT_ENDS_AT_UTC \}\}"/)
  assert.match(workflow, /Event__CollectionLeadDays="\$\{\{ vars\.EVENTWALL_COLLECTION_LEAD_DAYS \}\}"/)
  assert.match(workflow, /--web-sockets-enabled true --always-on true/)
  assert.match(workflow, /--client-affinity-enabled true/)
  assert.match(workflow, /--src-path eventwall-copilotday-questions\.zip --type zip/)
  assert.match(workflow, /api\/public\/submission-config/)
  assert.match(workflow, /data-event-theme="copilotday"/)
})
