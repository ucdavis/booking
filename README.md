# Booking

Booking is a UC Davis application built from [web-app-template](https://github.com/ucdavis/web-app-template), with a .NET 10 backend and React frontend.

## Bootstrap status

- Repository: [ucdavis/booking](https://github.com/ucdavis/booking).
- Local development uses a dedicated `booking_devcontainer` SQL container on `127.0.0.1:14335`, with database `Booking`.
- To run before Entra is configured, copy `server/.env.example` to `server/.env` and set `Auth__UseLocal="true"`.
- Test targets `rg-booking-test` using `APP_NAME=booking` and the shared `DefaultPlan2` plan. Its public URL is https://booking-test.ucdavis.edu.
- Production targets `rg-booking-prod` using `APP_NAME=booking` and the shared `Nibbler` plan. Its public URL is https://booking.ucdavis.edu.
- Pushes and pull requests run validation. Automatic test deployment is enabled with `AZURE_TEST_READY=true`.
- The starter's remaining sample routes and notification examples remain as development references. Replace them as Booking's application features are implemented. Application roles still use the starter's sample policy in `UserService.cs`.
- GA4, SMTP, and external telemetry are not configured.

See [the customization guide](README.customization.md) for the remaining setup steps.

## Architecture

- **Backend**: .NET 10 Web API with ASP.NET Core
- **Frontend**: React 19 with Vite, TypeScript, and TanStack Router/Query/Table
- **Authentication**: See [Auth Configuration](#auth-configuration) for the default Entra flow and optional local sign-in
- **Styling**: Tailwind CSS
- **Development**: Hot reload for both frontend and backend
- **Development Integration**: ASP.NET Core `SpaProxy` launches Vite for Visual Studio users, while Vite proxies API and auth routes back to ASP.NET Core during development

## Run the Docker sandbox

With Docker and Compose installed, choose a unique project name for this checkout or worktree, then run these commands from its root:

```bash
export SANDBOX_PROJECT=booking-sandbox
export SANDBOX_PORT=5280
export SANDBOX_MAIL_PORT=8025
docker compose -p "$SANDBOX_PROJECT" -f .devcontainer/docker-compose.sandbox.yml up --build --wait
```

Use a distinct `SANDBOX_PROJECT` for every checkout and different app and inbox ports for sandboxes running concurrently. Keep these same values for every command that manages this sandbox, including in a new terminal. Compose rejects an unset or empty `SANDBOX_PROJECT`. See [multiple sandboxes](docs/SANDBOX.md#ports-and-multiple-sandboxes) for a second worktree example.

Open [the sandbox](http://localhost:5280) and choose **Sign in as Basic User**, or use **Sign in as a person** with `sample@example.test` for the seeded requester. The image builds the current checkout's React app and .NET server. SQL Server starts first, then the app applies migrations. The startup seed creates a demo team, resources, and reservations. No host Node, .NET, `.env`, Entra registration, or SMTP account is needed. The first build needs internet access to download images and dependencies.

The [local inbox](http://localhost:8025) captures mail from the Notification page. Use **Basic User** at [local sign-in](http://localhost:5280/login) to sign in, or sign out there. Sample User and Basic User have fixed identities and claims. The **Sign in as a person** option accepts an exact email, IAM ID, or Kerberos ID, checking `Users` before Rosetta.

Restarting preserves database changes. To return to the original fixtures, remove this sandbox's containers and volumes, then start it again:

```bash
docker compose -p "$SANDBOX_PROJECT" -f .devcontainer/docker-compose.sandbox.yml down --volumes
docker compose -p "$SANDBOX_PROJECT" -f .devcontainer/docker-compose.sandbox.yml up --build --wait
```

This deletes the sandbox database and local sign-in keys. It does not affect the regular development database. Rebuild with `up --build --wait` after editing source. See [the sandbox guide](docs/SANDBOX.md) for ports, logs, and agent use.

## Set up for development

1. **Clone the repository**

   ```bash
   git clone https://github.com/ucdavis/booking/
   cd booking
   ```

2. **Configure authentication before starting**

   Copy the local configuration example:

   ```bash
   cp server/.env.example server/.env
   ```

   Choose an authentication mode under [Auth Configuration](#auth-configuration) and configure it in `server/.env` before starting the backend. This step also applies before opening the DevContainer.

   SMTP and external telemetry are optional. Leave their example settings disabled until you configure those services.

3. **Open In DevContainer**

   - Open the project folder in Visual Studio Code.
   - Click the prompt to open in container (or manually select from the command palette).

_Using the DevContainer is optional, but it will get you the right version of dotnet + node, plus install all dependencies and setup a local SQL instance for you_

4. **Start the application**

   **Inside DevContainer**: After the authentication configuration above, `postStartCommand` starts the application automatically.

   **Outside DevContainer (command line)**:

   Prerequisites:
   - [.NET 10 SDK](https://dotnet.microsoft.com/download)
   - [Node.js 22.18+](https://nodejs.org/) (includes npm)
   - Docker (for the local SQL Server container)

   With nvm, run `nvm install` and `nvm use` from the repo root to use the supported Node 22 line.

   On macOS, if .NET is installed under `/usr/local/share/dotnet` but `dotnet` is not on your shell's PATH, run `export PATH="/usr/local/share/dotnet:$PATH"` before the commands below.

   Install dependencies and start the app:
   ```bash
   npm ci
   cd client && npm ci && cd ..
   dotnet tool restore
   npm run db:up
   npm start
   ```

   `npm run db:up` starts the SQL Server container from the same Compose file used by the DevContainer. `npm start` starts the .NET backend on port `5165` with a CLI-specific launch profile, waits for health check, and then starts the Vite dev server on port `5173` which opens the browser.

   **Visual Studio (Windows)**:

   Prerequisites:
   - Visual Studio 2026 version 18.0 or later (for `net10.0` support)
   - [Node.js 22.18+](https://nodejs.org/) (includes npm)
   - Docker (for the local SQL Server container)

   Install dependencies and start the database:
   ```bash
   npm ci
   cd client && npm ci && cd ..
   dotnet tool restore
   npm run db:up
   ```

   Then open `booking.sln`, set the `server` project as the startup project, and press `F5`. `SpaProxy` starts Vite if needed and redirects the browser to the frontend dev server.

   **Visual Studio Code**:

   Prerequisites:
   - [.NET 10 SDK](https://dotnet.microsoft.com/download)
   - [Node.js 22.18+](https://nodejs.org/) (includes npm)
   - Docker (for the local SQL Server container)

   Install dependencies and start the database:
   ```bash
   npm ci
   cd client && npm ci && cd ..
   dotnet tool restore
   npm run db:up
   ```

   Then open the repo root in VS Code, install the recommended extensions when prompted (at minimum the Microsoft C# extension), choose `Full Stack: VS Code` in **Run and Debug**, and press `F5`. VS Code builds and launches the backend with the `http-cli` launch profile, starts Vite after the backend health check passes, and opens the app in your default external browser at `http://localhost:5173`. For backend-only debugging, choose `Backend: ASP.NET Core + Swagger`.

5. **Access the application**

In development, the frontend runs from **http://localhost:5173** and proxies backend requests to ASP.NET Core on **http://localhost:5165**.

- **Main App**: http://localhost:5173
- **Backend API**: http://localhost:5165/api/*
- **API Documentation (Swagger)**: http://localhost:5165/swagger
- **Health Check**: http://localhost:5165/health
- **Visual Studio F5**: launches through the backend profile, then redirects to the Vite dev server on `:5173`

### Database configuration

The backend requires a SQL Server connection string.

Startup always applies migrations in every environment. Startup sample-data seeding requires `DevelopmentData__SeedOnStartup=true` and an environment of `Development` or `Test`. All other environments, including Production, skip sample seeding even if the flag is enabled. The Docker sandbox sets this flag.

The booking fixtures contain:

- **Users:** Sample User (`sandbox-10001`, `sample@example.test`, Kerberos `sample`) owns the reservations. Basic User (`sandbox-10002`, `basic@example.test`, Kerberos `basic`) has Admin and Approver memberships in **Demo Booking Team** (`demo-booking`). Neither is a site administrator. Existing user profiles and site-admin flags are preserved.
- **Spaces:** Resnick Center (`demo-resnick`) and Robert Mondavi Institute (`demo-rmi`), using `America/Los_Angeles`. These are fictional development records, not official facility imports.
- **Resources:** Room 1155, Teaching Lab 2215, its Bench A3, and Portable Projector. The lab is a nonreservable container; the bench needs manual approval, while the room and projector use automatic approval. New fixtures publish resource details; reruns preserve existing visibility choices.
- **Configurations:** One published configuration per resource, with a required purpose field, weekday opening hours of 8 a.m.–6 p.m., no billing rates, and public floor/feature metadata in `DetailsJson.catalog`. Existing untouched seed configurations receive that metadata through a new published version; existing reservation snapshots keep their original version.
- **Reservations:** Three single-occurrence series for Sample User: project planning in Room 1155 (approved, 10–11:30 a.m.), sample preparation on Bench A3 (pending, 9 a.m.–noon), and the graduate research symposium projector (approved, 1–3 p.m.). Each has an initial audit event. Billing is `skipped`; no invoices or payment credentials are created.

Dates are Monday/Wednesday/Friday of a week starting at least seven days after the demo team's initial creation date, in the spaces' time zone. Reruns do not move existing dates, reset canceled bookings, or overwrite resource edits and published configurations. Stable IAM IDs and submission keys prevent duplicate fixtures. Existing seeded reservation series identify resources after their names or slugs change; the lab is identified through its bench's parent link. Slugs locate fixtures on the initial seed or when no seeded series exists. Missing supporting records and team memberships are inserted; an existing reservation series is left intact even if its occurrences were deleted. All new records are saved in one database transaction. Concurrent startup seed attempts can encounter unique-key conflicts; run one seeding instance at a time.

To opt in without editing configuration files, start the backend with `DevelopmentData__SeedOnStartup=true` and `ASPNETCORE_ENVIRONMENT=Development` (or `Test`). Local passwordless sign-in itself remains Development-only. Basic User is available on the local sign-in page; the requester can use **Sign in as a person** with `sample@example.test`. A full sandbox volume reset restores fresh fixture dates. Find Resources, resource details, the reservation home summaries, and My Reservations now read database-backed APIs. Online booking, cancellation, live availability, and the remaining inventory/building/room prototypes are separate follow-up work.

The `RemoveWeatherForecasts` migration drops the legacy weather sample table and its rows. Startup applies pending migrations in every environment before considering sample seeding.


The read APIs are:

- `GET /api/catalog` and `GET /api/catalog/resources/{id}`: anonymous public catalog reads, limited to active spaces/resources with published configurations and a visible ancestor chain. Private roots hide all descendants. Availability-only entries expose identifiers and names, resource kind, building labels, hierarchy, time zone, reservation/approval flags, and published opening hours. Description, capacity, floor, and features require details visibility inherited from the root. Building addresses are returned only for buildings with a details-visible resource. Responses explicitly select these fields; they never return raw configuration JSON, billing settings, form answers, or other users' bookings.
- `GET /api/reservations/mine`: authenticated reads filtered by the effective active user's IAM identity. Owners can still see their bookings for archived/private resources, but links to unavailable catalog resources are omitted. The frontend formats dates in each reservation's time zone and separates upcoming bookings from history. Personal query caches are keyed by effective identity.

The existing layouts remain at `/temp`, `/temp/resources`, `/temp/resources/{id}`, and `/temp/reservations`; the last route now uses the authenticated layout. Availability labels are intentionally unverified, and availability-only filtering, booking submission, and cancellation controls remain disabled until the booking milestone. Missing records, empty lists, and failed requests have distinct states. No schema migration is needed for these read APIs or the display metadata.

- Outside DevContainer, the default development connection points to the SQL Server container published on `localhost:14335`.
- Inside DevContainer, `devcontainer.json` overrides `DB_CONNECTION` to use the internal Docker hostname `sql:1433`.

When you want to specify your own DB connection, provide it by setting the `DB_CONNECTION` environment variable (for example in a `.env` file) or by updating `ConnectionStrings:DefaultConnection` in `appsettings.*.json` (`.env` is recommended)

To run only the database outside DevContainer:

```bash
npm run db:up
```

This runs the `sql` service from `.devcontainer/docker-compose.yml` and exposes SQL Server on `localhost:14335`.

Useful companion commands:

- `npm run db:logs` to watch SQL Server startup logs
- `npm run db:down` to stop the container when you're done

### Auth Configuration

By default, the app uses OIDC with Microsoft Entra ID (Azure AD). In this mode, set `Auth__ClientId` in `server/.env` to your app registration's client ID before starting the backend. Startup rejects the template's placeholder so copied projects cannot accidentally authenticate as the template app.

The Docker sandbox enables local sign-in with `Auth__UseLocal=true`, without requiring Entra configuration. To use it in ordinary development, set the same flag in `server/.env`. The flag defaults to false, and startup rejects it outside the `Development` environment. When an Entra client ID is also configured, **Continue to normal login** starts the usual Entra sign-in and returns to the requested page. The button is disabled when Entra is not configured. Both development login paths replace the same session cookie; signing out of an Entra session also signs out of the identity provider.

Local sign-in offers Basic User and **Sign in as a person**. Enter an exact email, IAM ID, or Kerberos ID; the lookup checks `Users` first and then Rosetta. If more than one person matches, use their unique IAM ID. Existing inactive application users cannot sign in, and a new Rosetta profile must have the IAM ID, Kerberos ID, and email described below. No password is required in this development-only mode. The local identity uses the person's IAM ID, name, and campus email, receives the `User` application role, and uses their existing database site-admin flag and team memberships. Signing in creates their `Users` row with Kerberos if needed without creating team memberships or granting extra permissions, except for any explicitly configured development admin IAM IDs described below.

For a new application registration, redirect URIs, and app-specific auth settings, follow [the customization guide](README.customization.md#3-microsoft-entra-id-azure-ad-app-sign-in-setup).

Each login creates or updates a `Users` row by IAM ID, refreshing the name and login timestamps while preserving application-managed flags. Entra users receive their campus email and Kerberos login ID from Rosetta on creation; later logins preserve those values. Local sign-in uses its local profile email and Kerberos ID when available. Sign-in requires a name and the `ucdPersonIAMID` claim and fails if the user record cannot be saved. To configure the IAM claim, follow [Authentication](https://app.notion.com/p/caes-cru/Authentication-2eae70f674118020ba74e953828d2591?source=copy_link).

To grant yourself or other users admin status during development, add a comma-separated list of IAM IDs to `server/.env`:

```dotenv
DevelopmentData__AdminIamIds="123456789,987654321"
```

Restart the backend and sign in again. In the `Development` environment, a matching IAM ID sets `Users.IsAdmin` to `true` when the user record is created or updated at login. The record does not need to exist beforehand. Matching uses complete, case-sensitive IAM IDs; surrounding spaces and empty entries are ignored. This setting is independent of sample-data seeding and is ignored outside Development. It leaves `IsActive` and other users' admin flags unchanged. Removing an ID or clearing the setting does not revoke an admin flag already saved in the database.

For local sandbox users, the IAM IDs are `sandbox-10001` (Sample User) and `sandbox-10002` (Basic User). This setting updates the database admin flag; the template's fixed `User` and `SampleRole` claims stay unchanged. The Docker sandbox excludes host `.env` files, so pass `DevelopmentData__AdminIamIds` to the app container's environment when using Docker.

For local development and hosted calendar connections in Site administration,
see [Graph authentication, token persistence, and calendar access](docs/GRAPH-DEVELOPMENT.md).
An approved Web redirect URI and IT-authorized account are required before its first sign-in.
Test meetings with email invitations are available to site administrators when the
backend environment is named `Development` or `test`; they are hidden and blocked
in `prod`. The UI follows the backend environment regardless of the frontend build
mode, with no additional feature flag.

### Key Vault secrets

Graph reads its client secret directly from the environment Key Vault under the
fixed name `azure-client-secret`, including in local Development. Calendar IDs
use Booking's existing `Auth__TenantId` and `Auth__ClientId`. There are no separate
Graph ID overrides. Set the GitHub Environment variable
`GRAPH__REDIRECT_URI`; deployment maps it to `Graph__RedirectUri`. No client secret
or vault reference is passed through GitHub. Each calendar operation reads the
latest credential, so rotation needs no app deployment or restart. The hosted MSAL
cache is saved separately in `graph-calendar-token-cache`, created by the app after
verified sign-in; local Development keeps the token cache in files. See
[Graph credential setup](docs/GRAPH-DEVELOPMENT.md#hosted-setup-and-rotation).

`ISecretsService` provides asynchronous reads and writes by secret name. Configure
`Azure__KeyVaultUrl` when the service is needed. Azure deployment creates a vault in
each environment's resource group, grants the App Service's managed identity access
to that vault, and sets the URL automatically.

For local development, sign in with Azure CLI using `az login`
and set only the test vault URL in your ignored `server/.env`:

```dotenv
Azure__KeyVaultUrl="https://<test-vault-name>.vault.azure.net/"
```

An operator must grant your user or developer security group **Key Vault Secrets Officer**
on the test vault for reads and writes. See [local development access](infrastructure/azure/README.md#local-development-access)
for setup. The service uses `DefaultAzureCredential` to authenticate with your Azure CLI
login locally. Hosted environments explicitly use `ManagedIdentityCredential`.
Calendar credentials and legacy `Azure__*` credentials do not change vault authentication.

Local sign-in and unrelated features, including the Docker sandbox, can run without
Key Vault settings because the client is created on demand. The sandbox does not inherit
your host's Azure CLI login; use the backend running on your host to test features that
need the real test vault.

The secrets service returns the latest secret value and creates a new version on each
write. Keep only the secret name in the team record; never return the saved credential
to the browser or log it. Missing secrets and Azure authentication or permission
failures propagate to the caller.

### Team payments connection

Set `Payments__BaseUrl` in `server/.env` to the HTTPS Payments service root, such as
`https://payments-test.ucdavis.edu`. Azure deployments use the GitHub Environment
variable `PAYMENTS_BASE_URL`; see [payments deployment settings](infrastructure/azure/README.md#payments-base-url).
Configure Key Vault access as described above. Teams without a payments connection
can still be viewed without either service configured.

Site administrators and team administrators can set or replace a Payments API key
from the team's **Overview** page. Booking validates the submitted key with
`GET /api/team/` before saving it, then stores it under a generated Key Vault secret
name and saves that reference and the returned `PaymentsTeamSlug` together. Each save
uses a new secret name so concurrent replacements cannot mix credentials and slugs.
Previous secrets are retained; a failed database save can leave an unused new secret.

The overview checks the current stored key on load and through **Check connection**.
It shows the Payments team name when verification succeeds, distinguishes rejected
or disabled keys from temporary connection failures, and retains the saved slug when
verification fails. Only administrators receive a masked saved key: its first and
last three characters with `*` between them (keys of six or fewer characters are
fully masked). The saved raw key is never returned to the browser.

`IPaymentsService.GetTeamForApiKeyAsync` verifies a candidate without saving it.
`GetTeamAsync` accepts a team's `PaymentsApiKeySecretName` and reads its latest value
for each call. Both return `null` for a rejected key and throw on connection failures.
The service takes explicit credentials or vault references and cancellation tokens,
with no dependency on the current user or HTTP request, so jobs and workers can reuse
it. Web endpoints enforce team authorization before invoking it. Only team lookup is
implemented; other Payments operations can be added to this service later.

### Aggie Enterprise chart string validation

Configure the six `AggieEnterprise__` settings in `server/.env.example` in your local
`server/.env` or deployment environment: `GraphQlUrl`, `ConsumerKey`, `ConsumerSecret`,
`TokenEndpoint`, `ScopeApp`, and `ScopeEnv`. Both endpoints must use HTTPS. The service
combines the scope settings as `ScopeApp-ScopeEnv`. Configuration is required only
when chart string validation is used.

Inject `IAggieEnterpriseService` and call `ValidateChartStringAsync(chartString, cancellationToken)`
for basic GL or PPM validation through `AggieEnterpriseApi`. The result preserves the
input in `ChartString`, reports `IsValid`, and sets `ChartType` to `GL`, `PPM`, or `null`
when the format is unrecognized. Validation and API errors appear in `Messages`,
and segment warnings appear in `Warnings`. `Message` and `Warning` join their
respective arrays with spaces. Warnings alone do not make a chart string invalid.
Connection or configuration failures return an invalid result with a safe message;
caller cancellation is propagated. The service performs no account conversion or
transaction-specific checks. The basic GL check applies Aggie Enterprise
cross-validation rules (CVRs).

### Rosetta directory lookup

Configure the installed Rosetta client in `server/.env` using the placeholders in `server/.env.example`:

```dotenv
RosettaClient__BaseUrl="<Rosetta API base URL, optionally containing {version}>"
RosettaClient__TokenUrl="<OAuth token endpoint>"
RosettaClient__ClientId="<client ID>"
RosettaClient__ClientSecret="<client secret>"
# Optional: use the scope granted to this client.
# RosettaClient__Scope="read:public"
```

The `.env` values bind directly to the client's options; no matching entries in `appsettings.json` are required. The client supplies its default API version and timeout.

On a new Entra user's first login, Rosetta supplies the name, campus email, and Kerberos login ID by IAM ID. A missing or incomplete profile, or a directory failure, prevents partial user creation. Later logins refresh the name and login timestamps while preserving the saved campus email and Kerberos, since Entra's login address may be a health address. The fictional Sample User and Basic User choices work without Rosetta.

Site-admin and team-member searches first check `Users` by exact email, IAM ID, or saved Kerberos login ID. If no complete local profile matches, they query Rosetta by those identifiers. Results require an IAM ID, Kerberos ID, and email; incomplete profiles are omitted. Adding access rechecks the selected IAM ID in Rosetta and requires all three fields. New users receive the Rosetta name, campus email, and Kerberos ID; an existing user's missing email and Kerberos ID are populated while their existing profile values and application activity flag are preserved.

Rosetta's email filter accepts `ucdavis.edu` addresses and subdomains; existing Users email matches can use other domains. IAM IDs sent to Rosetta must contain exactly ten digits. Unsupported remote search formats return no matches.

A Rosetta person is returned only when they have an IAM ID, Kerberos login ID, and campus email. Their name uses Rosetta's display name, then lived name, with IAM ID as the fallback; legal-name fields are not used. The adapter ignores provisioning status and other eligibility fields. Empty or masked identifiers and email addresses are treated as unavailable. Search accepts campus and health email matches, but only the campus email is returned for storage; a health email never substitutes for a missing campus email. Personal email is not used.

Emulation uses the same Users-first search and requires the IAM ID, Kerberos ID, and email described above for search results and new targets. Existing complete accounts can be selected without a directory lookup; incomplete accounts use Rosetta to fill missing email and Kerberos values when available. During emulation, each request checks the stored account's application activity flag. The two fictional sandbox accounts can still be emulated offline in local mode.

`Users.Kerberos` stores the optional Kerberos login ID, and `/api/user/me` reads it from the current user's row. The application no longer maps or queries the People table. The `AddUserKerberosAndRemovePeople` migration adds the nullable `Users.Kerberos` column and drops People. Startup applies this migration automatically. Existing users are not backfilled by the migration, and rolling it back recreates the People schema without restoring its deleted rows.

### Google Analytics (GA4)

Booking retains the starter's route-change tracking helper:

- Add the GA bootstrap script in `client/index.html` when analytics is configured
- Route-change page view tracking is in `client/src/shared/analytics/AnalyticsListener.tsx`

The GA bootstrap script is disabled until Booking has a real measurement ID. Add the script to `client/index.html` with that ID in both places:

1. `https://www.googletagmanager.com/gtag/js?id=...`
2. `gtag('config', '...')`

### Health check

The health check endpoint (`/health`) is configured to return the status of the application and its dependencies. It includes a database health check to ensure the SQL Server connection is healthy. See [Health Checks](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0#entity-framework-core-dbcontext-probe).

## Azure Deployment

GitHub Actions is the primary deployment path. Start with the [Azure deployment guide](infrastructure/azure/README.md); it links to the detailed bootstrap instructions and describes the production SQL networking prerequisite.

Cloud deployments use `APP_NAME=booking`, with `rg-booking-test` and `rg-booking-prod` in their respective subscriptions. Shared plans remain `DefaultPlan2` and `Nibbler`. Production SQL permits the App Service’s possible outbound addresses through individual firewall rules. See [Azure deployment](infrastructure/azure/README.md) for rebuild and DNS cutover status.

For GitHub Environments, the one-time OIDC bootstrap, deployment settings sync, local deploy scripts, and first-deploy caveats, see [Azure Deployment Setup](README.customization.md#5-azure-deployment-setup). For the hosting flow and key deployment files, see [Development Architecture](docs/ARCHITECTURE.md#azure-hosting-flow).

## Development

### Development Architecture

In development, ASP.NET Core runs on port `5165`, Vite serves the frontend on port `5173`, and Vite proxies backend routes to ASP.NET Core. Visual Studio uses `SpaProxy` to start Vite and redirect the browser to it.

For request-flow diagrams, production behavior, and key file responsibilities, see [Development Architecture](docs/ARCHITECTURE.md).

### Backend Development

The backend is configured with hot reload via `dotnet watch`. Any changes to C# files automatically restart the server. Visual Studio users can also run the `server` project directly with `SpaProxy`.

### Frontend Development

The frontend uses Vite's hot module replacement (HMR). Changes to React components, TypeScript files, and CSS are reflected immediately by the Vite dev server.

### VS Code Debugging

The repository includes `.vscode/launch.json` and `.vscode/tasks.json` so the standard VS Code workflow works out of the box:

- `Full Stack: VS Code` launches the backend debugger, starts the Vite dev server, and opens the frontend in your default external browser.
- `Backend: ASP.NET Core + Swagger` launches only the backend and opens Swagger when Kestrel is ready.

The VS Code flow intentionally uses the `http-cli` launch profile instead of the `SpaProxy` profile so terminal and editor-driven debugging both avoid the duplicate browser-launch behavior from the ASP.NET Core side.

### Authentication Flow

1. Frontend routes requiring authentication redirect to the backend's login endpoint
2. Backend uses the mode described under [Auth Configuration](#auth-configuration)
3. Upon successful authentication, a same-site cookie is set
4. Frontend API calls automatically include the authentication cookie
5. Backend validates the cookie for protected endpoints

After sign-in, `/login?returnUrl=...` accepts only local paths such as `/fetch?sort=date`. Missing or external destinations fall back to `/`.

## Testing

### Client tests

- Run `cd client && npm test -- --run` to execute the Vitest suite once.
- Use `npm run test:watch` inside `client/` for red/green feedback while you work.
- Tests run against a jsdom environment with Testing Library so you do not need the backend running.

### Server tests

- Run `dotnet test` from the repository root to execute the .NET test project included in `booking.sln`.
- Alternatively, target the project directly with `dotnet test tests/server.tests/server.tests.csproj`.
- The tests use EF Core's in-memory provider (see `tests/server.tests/TestDbContextFactory.cs`) so no SQL Server instance is required.

## Updating Dependencies

### Client

- JavaScript/TypeScript packages: run `npm outdated` at the repository root and inside `client/` to see what can be updated. Use `npm update` in each location for compatible updates, or `npm install <package>@latest` when you need to jump to a new major version.
- After updating Node packages, reinstall if needed (`npm install`, `cd client && npm install`) and rerun key checks like `cd client && npm run lint`, `cd client && npm test`, and `dotnet test`.

### Server

.Net is a bit more complicated, but we're going to use the dotnet-outdated tool to help.

Run the following command from the repository root:

```
dotnet-outdated
```

and it'll show you a nice table of what can be updated. Be careful when updating major versions, especially with packages that are pinned to the .net version.

You can update individual packages or you can use the `--upgrade` flag to update all at once. Here's a nice way to do it and only update minor/patch versions:

```
dotnet-outdated --upgrade --version-lock Major
```

If you update `Microsoft.EntityFrameworkCore.Design` or another package that a tool depends on, you'll want to update that tool as well to match, ex: `dotnet tool update dotnet-ef --local --version 10.0.1`. That will update it for you but also set the value in our `dotnet-tools.json` so it's consistent for everyone.

And as always, after updating dependencies, make sure to run `dotnet build` and `dotnet test` to verify everything is working.

## Project Structure

```text
.
├── client/                  # React frontend
│   ├── src/
│   │   ├── routes/          # TanStack Router routes
│   │   ├── queries/         # TanStack Query hooks
│   │   ├── lib/             # API client and utilities
│   │   └── shared/          # Shared components
│   ├── package.json
│   └── vite.config.ts
├── server/                  # .NET backend
│   ├── Controllers/         # API controllers
│   ├── Helpers/             # Utility classes
│   ├── Properties/          # Launch settings
│   ├── Program.cs           # Application entry point
│   └── server.csproj        # SpaProxy + publish integration
├── infrastructure/azure/    # Azure Bicep templates and local deployment scripts
├── .github/workflows/       # CI/CD and reusable Azure App Service deployment workflow
├── package.json             # Root dev orchestration scripts
└── booking.sln                  # Visual Studio solution file
```

## Available Scripts

### Root Level

- `npm start` - Starts both backend and frontend with hot reload
- `npm run start:server` - Starts only the ASP.NET Core backend
- `npm run start:client` - Starts only the Vite dev server

### Client Directory

- `npm run dev` - Start Vite development server
- `npm run dev:open` - Start Vite development server and open the browser
- `npm run build` - Build for production
- `npm run lint` - Run ESLint
- `npm run preview` - Preview production build
- `npm test` - Run tests

### Server Directory

- `dotnet run` - Start the .NET application
- `dotnet watch` - Start with hot reload
- `dotnet build` - Build the application
- `dotnet test` - Run tests
