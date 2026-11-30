# Connect the Graph calendar

Booking login and calendar authorization are separate. Booking's cookie/OIDC login
establishes the application session. A site administrator then connects the
Microsoft account whose default calendar should be connected. The connection does
not replace the administrator's Booking session or use `/signin-oidc`.

Local development uses a local file token cache. Hosted test and
production environments use their own Key Vault secret for the token cache. No
Blob storage, database tables, or migrations are required.

## Registration prerequisites

IT must confirm the Graph confidential-client registration, a sign-in-capable
calendar account, delegated `Calendars.ReadWrite` consent, and the account's MFA /
Conditional Access requirements. Application permissions are not used.

Register the callback as **Web**, not SPA or Mobile/Desktop:

- Local UI: `http://localhost:5173/api/development-graph/callback`.
- Hosted: `https://<approved-booking-host>/api/development-graph/callback`.
- Optional standalone CLI: `http://localhost:5000/auth/callback`.

`Graph__RedirectUri` must match the registered URI exactly. Local UI requests use
Vite's existing `/api` proxy. Hosted callbacks require public HTTPS. No callback URI
is inferred from an incoming request. Using the same origin for Booking and the
callback preserves the original Booking session and correlation cookie.

`Calendars.ReadWrite` is the only accepted Graph scope. MSAL supplies `openid`,
`profile`, and `offline_access`. `User.Read`, shared-calendar scopes, and `.default`
are rejected. The implementation discovers `/me/calendar` for the account that signs in. No
calendar-email setting is required, and another user's shared calendar is not selected.

## Local configuration

Reuse the application's existing Azure registration and credentials. Graph reads
`Azure__TenantId`, `Azure__ClientId`, and `Azure__ClientSecret` directly; there are
no separate Graph credential overrides or application-secret vault references.
The same registration must have the delegated calendar permission and approved
calendar callback from the prerequisites above.

| Setting | Value |
| --- | --- |
| `Azure__TenantId` | Existing application tenant GUID |
| `Azure__ClientId` | Existing application client GUID |
| `Azure__ClientSecret` | Existing application secret value |
| `Graph__RedirectUri` | Registered calendar callback URI |

The calendar callback is separate from Booking login's `/signin-oidc` callback.
Configure it through the existing private configuration mechanism. OS environment
variables take precedence. Local token persistence uses files and does not contact
Key Vault.

Start normally with `npm start`, sign into Booking as an active site administrator,
stop emulating, and open `/admin`. The development panel also allows a read-only
connectivity check and an explicit test-meeting write.

The optional CLI remains Development-only and uses the same local cache:

```sh
cd server
ASPNETCORE_ENVIRONMENT=Development Graph__RedirectUri=http://localhost:5000/auth/callback dotnet run --no-launch-profile -- --graph-calendar-test
```

The CLI callback requires its own registered Web URI and an available port. Run
one local cache writer at a time; stop the backend before running the CLI probe.
The Docker sandbox does not inherit your host Azure CLI credentials.

## Key Vault credentials and future federation

Hosted connections reuse `Azure__TenantId`, `Azure__ClientId`, and
`Azure__ClientSecret` already configured in Azure App Service. The application
reads those settings at runtime; no separate Graph tenant/client settings or
client-secret entry in Key Vault are needed. Set `Graph__RedirectUri` to the
registered calendar callback for that environment.

Only the mutable token cache needs a Key Vault secret. The application always uses
the fixed name `graph-calendar-token-cache` and creates it after verified Microsoft
sign-in. Neither the name nor the token contents need deployment parameters. The
application credential is not included in the cache secret.

`Azure__KeyVaultUrl` selects the environment vault and is supplied by the existing
Bicep template. Because the Azure credential trio is configured, the existing
secrets service uses that service principal for vault access. It must have secret
read/write access to the environment vault; granting access only to the App
Service's managed identity does not authorize that service principal. The existing
secrets service remains unchanged.

Federated application credentials remain a future replacement for
`IGraphClientFactory`. Federation does not by itself remove delegated calendar
consent, refresh tokens, or reconnect requirements. Deployment OIDC federation is
separate from runtime Graph authentication.

## Hosted deployment through Bicep

The existing template creates environment-specific vaults, grants the App Service
identity **Key Vault Secrets Officer** (read/write), and sets the vault URI. Graph
uses the existing Azure service-principal credentials as described above; ensure
that identity also has vault access. No additional Graph parameters are added to
`main.bicep`, `compute.bicep`, or `deploy.sh`. They do not provision a client-secret
entry, the token-cache secret, or token values for calendar authentication.

Maintain the existing `Azure__TenantId`, `Azure__ClientId`, and `Azure__ClientSecret`
settings in App Service, and configure `Graph__RedirectUri` there for the approved
public HTTPS callback. Infrastructure deployments replace the settings managed by
their templates; preserve or reapply these runtime settings through your existing
configuration process when deploying infrastructure.

The connection interface is available to site administrators in all environments;
no enablement flag is required. Missing credentials, callback configuration, or
vault access produce configuration guidance instead of starting sign-in.

**Exactly one effective backend writer is required.** This includes deployment
slots, previous deployments, maintenance tools, or other apps using the same cache
secret. There is no confirmation setting, distributed lock, or automatic scale
restriction. Do not enable autoscale or overlapping writers.
The process-wide connection service serializes operations only within that process.
Use separate vaults and accounts for test and production; do not transfer local
cache files or cache secrets between environments.

Pending authorization attempts are bounded, single-use in-memory entries bound to
the original Booking session with a ten-minute lifetime. Restarting mid-sign-in
invalidates the attempt; start again. The existing Booking session encryption-key
persistence must also remain valid across restarts. Configure ingress/platform
request logging so callback authorization-code query strings are not recorded.
ASP.NET hosting diagnostic request logs are suppressed, and
OpenTelemetry excludes the calendar callback.

## Connect, verify, and activate

1. An authenticated, non-emulating site administrator opens `/admin`.
2. **Connect Calendar** prepares a same-origin antiforgery-protected POST. The
   server creates OAuth state, PKCE, and a session-bound HTTP-only correlation
   cookie. The browser navigates to Microsoft with `prompt=login`.
3. The dedicated callback rechecks the administrator's original Booking session,
   consumes the attempt once, and validates state. It never challenges Booking
   login with callback parameters in a return URL.
4. Code exchange happens in a fresh, temporary MSAL cache. The old active cache is
   not loaded or modified during the exchange.
5. Using the returned token, the server reads `/me/calendar` metadata and requires
   a nonempty calendar ID, a valid owner email, and `canEdit: true`. This becomes
   the calendar identity saved with the connection; it is not compared with an
   environment-provided target address.
6. Only after verification does it persist the full cache and selected account.
   Success is reported after persistence completes. Failed sign-in, verification,
   or a rejected save does not deliberately replace the prior connection.

A storage timeout can leave the save outcome uncertain: Key Vault may have accepted
it before the response was lost. The UI reports failure, never optimistic success;
check status before retrying. No automatic rollback to an older credential is
attempted.

Status means authentication is cached, not that access is guaranteed indefinitely.
The read-only check acquires a token silently, verifies the saved calendar identity
and write access, and then saves changed state. Revocation, expiration, Conditional Access,
and consent changes can still require reconnecting.

## Token persistence and recovery

`IGraphTokenCacheStore` isolates storage from MSAL authentication. The snapshot
contains schema version, environment, tenant, client, discovered calendar ID/owner,
selected Microsoft account ID, update time, and MSAL's complete Base64-encoded cache. The
application does not trim token fields or manually refresh tokens.

Local files are unencrypted under the Git-ignored, Docker-excluded
`server/.graph-token-cache/` directory. New saves atomically replace a
`<tenant>.<client>.connection.json` document. Existing `.msalcache` and `.account`
files are read for backward compatibility until a new document is saved. The new
document then becomes authoritative; legacy files are no longer updated. To reset
locally, stop all cache users, delete the directory, and reconnect.

Hosted reads retrieve the latest named Key Vault secret. Only `SecretNotFound`
means no connection yet; forbidden access, vault failures, or corrupt data do not
silently become an empty connection. Metadata is checked against the environment
and application. Version-one snapshots and legacy files are still readable; a
successful connectivity check verifies and upgrades their calendar metadata. Later
operations require the saved owner and calendar ID to match Microsoft's current
response. If the default calendar changes, reconnect explicitly to approve it. A
recognized corrupt cache leaves the reconnect button available, so a newly verified connection can replace it.

Normal operations reuse valid tokens without writing. When MSAL changes the cache
(e.g. a successful refresh), the app explicitly saves the updated snapshot before
reporting a successful check or proceeding with its Graph write. It does not save
on every request or refresh on a background timer. Refresh failure does not trigger
automatic interactive sign-in.

Every Key Vault save creates a new version under the same secret name. Version
history accumulates; individual versions cannot be deleted. No retention cleanup,
backup rotation, or fallback to older versions is implemented. The final UTF-8 JSON
value, including Base64 and metadata, is checked against 25 KB before any write.
Oversize values fail without truncation. A future storage implementation can replace
Key Vault without changing the calendar authentication workflow.

## Development test meetings

The write endpoint and recipient form are available when the backend environment
is named `Development` or `test`. They are blocked in `prod` and other environments.
The frontend follows this backend capability regardless of its build mode. No
additional feature flag is required. A valid recipient is one plain email
address, at most 254 characters, with no display name or line breaks. Validation
checks syntax, not mailbox existence or delivery.

Test meetings use the connected account's default calendar. The server verifies
the saved calendar ID, owner, and write access again using the same token used to
create the event. There is no fixed mailbox allowlist. It
creates a 30-minute test event at the schedule currently configured in code, with
the entered recipient as a required attendee. Fixed-date scheduling assertions
are intentionally absent so that manual development times can change.

There is no conflict detection, automatic cleanup, or automatic create retry. A
later intentional submission creates another event. Graph success does not prove
inbox delivery. If the create response is uncertain, inspect the calendar before
retrying to avoid duplicate invitations.

## Validation

```sh
dotnet test tests/server.tests/server.tests.csproj
cd client
npm test -- --run src/test/developmentCalendar.test.tsx
npm run build
```

Tests use synthetic credentials and fake token/vault/Graph responses, plus local
HTTP callback hosts. They cover staged activation, failed/canceled reconnects,
refresh persistence, unchanged-cache reads, restart recovery, legacy local caches,
invalid and cross-environment data, size limits, access guards, and safe errors.
They do not establish live vault permissions, real consent/MFA, token revocation,
or invitation delivery. Verify those manually in hosted test before production.
