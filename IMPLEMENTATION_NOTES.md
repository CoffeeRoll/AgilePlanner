# AgilePlanner — Implementation Notes

This change set implements the four requested areas. It was authored without a local
build (no .NET 10 SDK in the authoring environment), so **build once in Visual Studio /
`dotnet build` before running** and address any environment-specific issues.

## 1. Keycloak integration + default admin user
- New project **`AgilePlanner.IdentityProvisioner`** (Worker) added to the solution
  (`AgilePlanner.slnx`). It was already referenced by `AppHost` but did not exist.
- On startup it authenticates to the Keycloak Admin API and idempotently provisions:
  realm `agileplanner`, public web client `StoreWeb` (PKCE + an `account` audience mapper),
  client scope `store:all`, realm role `admin`, and a **default user `admin` / `Admin123!`**.
  It then seeds a matching row in the application `Users` table.
- `AppHost` now passes explicit Keycloak bootstrap credentials (`admin` / `Admin123!`) to
  both the Keycloak container and the provisioner so the admin API login works.
- The provisioner runs after the DB migrator and the API/Web wait for it to complete.

## 2. Repositories / services / controllers
Full CRUD stacks added for **Project, Board, BoardColumn (columns), Swimlane, User**, and the
existing **Card** stack was completed (list, get, update, soft-delete). New/updated DTOs live in
`AgilePlanner.Dtos` (added Create/Update/read DTOs; fixed `CardDto`/`BoardDto` which incorrectly
used `Guid` ids instead of `long`). AutoMapper profiles added for every type. All repositories
and services are registered in `AgilePlanner.ApiService/Program.cs`. API controllers are under
`api/v1/...` and require authentication (`[Authorize]`).

## 3. Database migration on startup
`AgilePlanner.ApiMigrationService` already applies migrations on startup. The EF model snapshot
had drifted from the `User` entity, so a new migration **`20260627120000_KeycloakAndUserModel`**
was added (hand-authored, since `dotnet ef` was unavailable): it aligns the `Users` table with the
identity model and introduces the `Project`↔`User` many-to-many join table (`ProjectUser`,
configured in `ApplicationDbContext.OnModelCreating`). Verify the migration with
`dotnet ef migrations list` and regenerate if your tooling prefers.

## 4. Web UI (Blazor)
Per your direction the UI uses **Blazor** (existing Web infrastructure). Login is **required**
(Keycloak OIDC + cookie session, app-wide fallback authorization policy; login/logout endpoints
in `Program.cs`, nav bar shows the user + log out). Pages: `/projects` (list/create/delete),
`/projects/{id}` (boards), `/boards/{id}` (Kanban columns + cards). They render as static
server-side Blazor so the signed-in user's access token is forwarded per-request to the API via
`AccessTokenHandler` on the typed `AgilePlannerApiClient`. The broken sample `Weather`/`Counter`
pages were neutralized (file deletion was not permitted in the authoring environment).

## Default credentials
- Realm: `agileplanner`  •  User: `admin`  •  Password: `Admin123!`
- Keycloak bootstrap admin (master realm): `admin` / `Admin123!` (set in `AppHost`).
Change these for anything beyond local development.
