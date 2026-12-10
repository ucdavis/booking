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

`Graph__RedirectUri` must match the registered URI exactly. Local UI requests use
Vite's existing `/api` proxy. Hosted callbacks require public HTTPS. No callback URI
is inferred from an incoming request. Using the same origin for Booking and the
callback preserves the original Booking session and correlation cookie.

`Calendars.ReadWrite` is the only accepted Graph scope. MSAL supplies `openid`,
`profile`, and `offline_access`. `User.Read`, shared-calendar scopes, and `.default`
are rejected. The implementation discovers `/me/calendar` for the account that signs in. No
calendar-email setting is required, and another user's shared calendar is not selected.

## Calendar configuration

Calendar authentication and Key Vault access use different identities. The calendar
uses Booking's existing login registration: `Auth__TenantId` and `Auth__ClientId`
supply its IDs. There are no separate Graph ID overrides. That registration must
have the delegated calendar permission and approved callback from the prerequisites
above. The deployment identity's `AZURE_CLIENT_ID` is unrelated.

The application reads the calendar client secret directly from the environment's
Key Vault under the fixed name `azure-client-secret`. An operator stores the
Entra credential's **Value**, not its Secret ID, under that name. The credential
must belong to the registration selected by the calendar client and tenant IDs.
There is no client-secret environment variable, configurable secret-name setting,
or App Service Key Vault reference.

| Setting | Value |
| --- | --- |
| `Azure__KeyVaultUrl` | Environment vault URL; supplied by Bicep in hosted environments |
| `Graph__RedirectUri` | Registered calendar callback URI |
| `Auth__TenantId` | Existing Booking login tenant GUID |
| `Auth__ClientId` | Existing Booking login client GUID |

Calendar authentication reuses Booking’s existing login tenant and client IDs and reads the application client secret directly from Key Vault. Configuration validation reports
all invalid or missing calendar IDs, callback, and scopes together before trying
to access the vault. Vault access failures then produce safe configuration guidance.

## Hosted setup and rotation

1. Store the Entra client secret value in the environment vault as
   `azure-client-secret`.
2. Set the GitHub Environment variable `GRAPH__REDIRECT_URI` to the registered
   calendar callback. For test, use
   `https://booking-test.ucdavis.edu/api/development-graph/callback`, registered
   exactly as a Web redirect URI in Entra.
3. Keep the existing `AUTH_TENANT_ID` and `AUTH_CLIENT_ID` variables for the Booking
   login registration. The calendar uses these same IDs; no additional ID
   variables are required.
4. Deploy the updated application and runtime settings. Verify the connection in
   `/admin` before creating a test meeting.

Both **CI/CD** and **Configure Azure** apply nonempty runtime variable values to
App Service. The local deploy wrapper accepts the same variable names. Changing a
GitHub variable alone does not apply it; run a deployment workflow. Calendar
settings remain optional for deployments that do not use the calendar. No client
secret or reference needs to be added to GitHub. If previously configured, remove
the obsolete `GRAPH__CLIENT_SECRET_REFERENCE` GitHub variable and the
`Graph__ClientSecret` App Service setting; neither is read by the new code.

Bicep already provisions the environment vault, the App Service system-assigned
managed identity, vault URL, and the identity's **Key Vault Secrets Officer** grant.
No additional Bicep parameters or role grants for the calendar registration are
needed. The application retrieves the credential through the same secrets service
used by Payments. There is no credential-value cache in the Graph client factory:
it requests the latest vault version each time it creates a Microsoft client.

To rotate, create a replacement credential in Entra and save its value as a new
version of `azure-client-secret`. The next calendar operation reads that value;
no GitHub update, App Service reference refresh, app restart, or deployment is
required. An operation already in progress may still use the earlier value. Verify
calendar access before revoking the old credential. Key Vault does not create or
renew the Entra credential itself. Vault failure stops the operation; no old
credential or environment-variable fallback is used.

## Local development

Local calendar operations also read `azure-client-secret` from Key Vault.
Configure the test vault URL through your private configuration mechanism and
sign in with `az login`. Your user or developer security group needs vault secret
read access. No shared client secret needs to be kept in a local configuration
file. The Docker sandbox does not inherit your host's Azure CLI login; use the
backend running on your host when connecting to the real test vault.

Set `Graph__RedirectUri` to the approved localhost callback. OS environment
variables take precedence. Start normally with `npm start`, sign into Booking as
an active site administrator, stop emulating, and open `/admin`. Local token
persistence uses files; only the application credential is retrieved from Key Vault.

## Key Vault access and token cache

Vault access is independent of calendar credentials. Hosted environments use
`ManagedIdentityCredential`; local Development uses `DefaultAzureCredential`,
including the developer's Azure CLI login. The secrets service ignores both the
legacy `Azure__*` credential trio and `Graph__*` application credentials. Payments
keys and calendar secrets therefore continue using the App Service identity when
calendar credentials are added or rotated. The calendar app registration does not
need Key Vault access.

The mutable token cache uses the fixed secret name `graph-calendar-token-cache`,
created by the application after verified Microsoft sign-in. No placeholder cache
secret or cached token values need to be deployed. The app registration's secret
and the mutable token cache are separate vault secrets with separate purposes.
The application credential is never saved in the token cache.

Federated application credentials remain a future replacement for
`IGraphClientFactory`. Deployment OIDC federation is separate from runtime calendar
authentication and does not remove delegated consent or reconnect requirements.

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

Tests use synthetic credentials and fake token/vault/Graph responses. They cover
staged activation, failed/canceled reconnects,
refresh persistence, unchanged-cache reads, restart recovery, legacy local caches,
invalid and cross-environment data, size limits, access guards, and safe errors.
They do not establish live vault permissions, real consent/MFA, token revocation,
or invitation delivery. Verify those manually in hosted test before production.
