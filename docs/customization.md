# Demo and branding

## Generic defaults

The product is **Event Social Post Wall**. Its sample event is **Community Event**
with `#communityevent`. Set your own [event settings](configuration.md) on all roles.
The visible question link comes from `Public__SubmissionSiteUrl`, not a baked-in
domain. Event names are treated as literal text, not markup or regular expressions.

The host can independently choose light/dark mode. Preferences are per browser.
Expanded cards and immersive controls remain keyboard accessible.

The runtime `Event__Theme` setting selects the event brand. It defaults to `copilotday`,
using Primer Brand, Mona Sans, and a single
GitHub Copilot style. The [Copilot Day Q&A page](getting-started.md#audience-q-a-design)
uses a light-only split form and a pausable Ducky divider. Where theme controls
are available, existing user style preferences remain separate per event theme.

For GitHub Copilot Day, configure every role with the same event settings:

```text
Event__Theme=copilotday
Event__Name=GitHub Copilot Day
Event__QuestionHashtag=#GitHubCopilotDay
Event__StartsAtUtc=2026-12-15T16:00:00Z
Event__EndsAtUtc=2026-12-15T20:00:00Z
Event__CollectionLeadDays=7
Event__CollectionTrailDays=7
```

Keep the existing `Event__Slug` when reusing an event database. This places
collection and event-window views between December 8, 2026 at 16:00 UTC and
December 22, 2026 at 20:00 UTC. Configure the dedicated question-site app through
the [Copilot Day questions workflow](deployment/github-actions.md#copilot-day-questions-release).
GitHub Copilot Day visuals are event-specific; see the third-party notices for
asset ownership and licensing.

For deeper customization, update the shared CSS variables in the React project's
`src/index.css` and `src/copilotday.css`. The Blazor question package copies the shared
theme and its assets. Rebuild all affected packages; do not edit deployed output.

Question identities do not identify a person or contact a third-party avatar
service. `copilotday` uses the GitHub mark alongside the portal badge;
the neutral `community` fallback uses the portal badge alone.
Copilot Day uses the official `@primer/react-brand` navigation, wall action
buttons, footer, and theme provider. The Blazor questions form and operational
Admin controls keep their existing behavior and use the same semantic color,
type, spacing, and border tokens. They are custom application patterns, not
certified Primer components. The wall retains its masonry layout for variable
length posts rather than converting it into a marketing card grid.

The wall has no decorative characters, pixel backdrops, or motion controls.
The information footer remains available in normal and immersive views.
Copilot Day Wall and Admin have light/dark controls but no style dropdown. Icons use
`@primer/octicons-react`; the Blazor questions site renders the matching SVG paths.

The server renders each page title from `Event__Name`; Copilot Day uses titles such
as "Live wall · GitHub Copilot Day" and "Ask a question · GitHub Copilot Day".
Public and Submission emit Open Graph/Twitter tags. Copilot Day adds a GitHub
favicon and the GitHub Copilot Day social card from the event page (no date, so
it works for any edition). Admin omits
sharing tags and always sends `noindex`.

Use the [public Primer Brand documentation](https://primer.style/brand/) for
component APIs and guidance. After upgrading the pinned dependency, run
`node tools\brand\sync-primer.mjs` and
`.\tools\licenses\generate-notices.ps1`, then commit the regenerated public
stylesheet and notices. This lets Submission publish without an npm restore.
The shared stylesheet is loaded only for Copilot Day. Do not copy internal
site-generator implementation or review artifacts into this repository.
This integration was checked against public docs and installed component
sources; it has not received a Primer Brand MCP review or launch approval.

## Standalone demo

For production-shaped local bundles instead of Vite:

```powershell
npm ci --prefix src\EventWall.Web
.\tools\demo\start-demo.ps1
```

This starts the wall on 5080, admin on 5081, and questions on 5082, all loopback-only.
The launcher generates a random staff passcode and prints it only to your local
terminal. Sign in as `admin`. Do not share recordings containing the passcode.

- `-Port 5280`: choose another three-port range.
- `-IntervalSeconds 10`: adjust fictional post arrival.
- `-SkipWebBuild`: reuse existing role-specific demo assets.
- `-StaffPasscode`: optional local override; avoid putting real credentials in shell history.
- `-Reset`: delete only the local demo SQLite database and reseed fictional data.
  Stop every process using that database first.

Never run this launcher alongside Aspire. Demo and non-demo local databases are
separate. Hosted demo resetting is a different, explicitly confirmed operation;
see [database operations](operations/database.md).

## Optional demo recording

`tools/demo` contains Playwright smoke tests and a narrated demo recorder.
Install its dependencies with `npm ci --prefix tools/demo`. The scripts expect
Microsoft Edge (`channel: msedge`); recording also requires `ffmpeg` on PATH.
They are optional tooling, not production dependencies.

With the standalone demo running, set `STAFF_PASSCODE` in the recorder's process
to that demo's generated value and run `npm run record --prefix tools/demo`.
Outputs go under ignored `demo-output`. Only record fictional data.
