# Commercial WMS API

CommercialWms.Api is an ASP.NET Core Web API for a commercial warehouse management system. It uses EF Core Code First to map the SQL Server schema and expose APIs for product catalog, suppliers, and related reference data.

For the current cross-session project status, confirmed business rules, migration state, and handoff instructions, see [HO_SO_DU_AN.md](HO_SO_DU_AN.md).

## Technology

- .NET 10 (SDK 10.0.401 is pinned in `global.json`)
- ASP.NET Core Web API
- Entity Framework Core 10.0.12
- SQL Server
- EF Core migrations and per-entity Fluent API configurations

## Database configuration

The Code First database is **`WareHouse`**. The checked-in `CommercialWms.Api/appsettings.Example.json` uses a placeholder SQL Server instance and Windows Integrated Authentication; it contains no username or password. Local `appsettings.json` and `appsettings.Development.json` files are ignored by Git.

Create a local settings file from the example if one does not already exist, then replace `SQLServerInstance` with your own SQL Server instance. Keep the database name `WareHouse` unless the team explicitly agrees otherwise. Do not use database `A` or `CommercialWMS` as the application target.

```powershell
Copy-Item CommercialWms.Api\appsettings.Example.json CommercialWms.Api\appsettings.json
```

Recommended local override with User Secrets:

```powershell
dotnet user-secrets init --project CommercialWms.Api
dotnet user-secrets set "ConnectionStrings:CommercialWms" "Server=localhost\SQLServerInstance;Database=WareHouse;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True" --project CommercialWms.Api
```

Alternatively, set an environment variable for the current PowerShell session:

```powershell
$env:ConnectionStrings__CommercialWms = "Server=localhost\SQLServerInstance;Database=WareHouse;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
```

Keep SQL-authentication credentials in User Secrets or another approved secret store. Never commit passwords, secret files, or personal connection details.

`databaseA.sql` is the provided schema reference only. Do not execute it to create or update the Code First database. The application does not call `EnsureCreated`, `EnsureDeleted`, or apply migrations at startup.

Authentication uses ASP.NET Core Identity and JWT. Configure both secrets outside Git before starting the API:

```powershell
dotnet user-secrets init --project CommercialWms.Api # Run once if the project has no UserSecretsId
$jwtSigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
$bootstrapKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
dotnet user-secrets set "Authentication:Jwt:SigningKey" $jwtSigningKey --project CommercialWms.Api
dotnet user-secrets set "Authentication:BootstrapKey" $bootstrapKey --project CommercialWms.Api
```

The API requires the JWT signing key at startup. The legacy bootstrap key is optional after provisioning; if configured, it must contain at least 32 UTF-8 bytes. The one-time **Khởi tạo Admin lần đầu** flow creates the legacy `Admin` role, not `SystemAdmin`; do not use the reserved username `VanCoAdmin`. Apply the reviewed P1 Identity/warehouse migration manually before bootstrap. The endpoint only succeeds while no user is assigned the `Admin` role. Remove the bootstrap secret after use with `dotnet user-secrets remove "Authentication:BootstrapKey" --project CommercialWms.Api`. No default administrator password or credential is stored in source control.

`VanCoAdmin` is provisioned separately as the single `SystemAdmin`. This explicit command requires the reviewed P1 migration to already be applied, Development environment, the configured SQL Server `localhost\SQL2022` / `WareHouse` target, and a password kept outside Git:

```powershell
dotnet user-secrets set "Authentication:SystemAdmin:Password" "<strong-unique-password>" --project CommercialWms.Api
dotnet run --project .\CommercialWms.Api\CommercialWms.Api.csproj -- --provision-system-admin --confirm-system-admin-database WareHouse
```

The command is idempotent for the correctly configured account, refuses conflicting or duplicate SystemAdmin identities, and does not apply migrations. It creates the `SystemAdmin` and `VanCoTester` role rows as needed and writes an audit event. It does not assign the legacy warehouse `Admin` role to `VanCoAdmin`. Keep the initial password private and change it through an approved out-of-band process; the current user schema has no forced-first-login-password-change flag.

Only the SystemAdmin area can manage accounts, assign roles, link employees, manage warehouse assignments, and view audit history. New role assignments are constrained by the API; `VanCoTester` must be the account's only system role. Warehouse `Manager`/`Staff` authority comes from active warehouse assignments, not from `SystemAdmin`. `VanCoAdmin` is reserved and cannot be created, modified, deactivated, or role-edited through normal user-management endpoints. SystemAdmin API access is path-restricted; tester accounts are limited to Products, Receiving, and Outbound API paths.

In Development, the legacy `/api/auth/demo-accounts` endpoint remains gated by `DemoLogin:Enabled`. The login page's central-warehouse quick-login controls are separate: they show only `NVKhoTong` and `QLKhoTong`, never render passwords, and authenticate through `/api/auth/login`. `VanCoAdmin` and the other legacy demo accounts are not offered by those controls.

Identity hashes passwords; it never stores the supplied password as plaintext. Sign-in accepts either username or email. Wrong username and wrong password intentionally share one response to avoid account enumeration; disabled and locked accounts return distinct errors. Successful sign-ins and administrative account/role actions are recorded in the existing `AuditLogs` table. Access tokens expire after 60 minutes and are kept in the current browser tab's session storage. The API revalidates the user, role and active warehouse assignments on authenticated requests.

After the reviewed migration has been applied by an authorized operator and the API is configured for the intended `WareHouse` instance, test login without printing the token:

```powershell
$credential = Get-Credential -Message "Commercial WMS administrator"
$password = [Net.NetworkCredential]::new("", $credential.Password).Password
try {
  $login = Invoke-RestMethod "http://localhost:5206/api/auth/login" -Method Post `
    -ContentType "application/json" `
    -Body (@{ userName = $credential.UserName; password = $password } | ConvertTo-Json)
  Invoke-RestMethod "http://localhost:5206/api/auth/me" `
    -Headers @{ Authorization = "Bearer $($login.accessToken)" }
} finally {
  Remove-Variable password, login, credential -ErrorAction SilentlyContinue
}
```

### Development quick login

Central-warehouse quick login is available only in `Development` when `WarehouseQuickLogin:Enabled` is `true`. Configure the two existing account passwords using .NET User Secrets. The dedicated `/api/auth/demo-accounts/central-warehouse` endpoint returns only these two credentials with `Cache-Control: no-store`; the UI displays only their exact usernames and submits the credentials to the normal `/api/auth/login` endpoint. The API authenticates with Identity and returns the usual token and warehouse scope. Enabling this feature does not create or modify accounts.

```powershell
dotnet user-secrets set "WarehouseQuickLogin:Enabled" "true" --project CommercialWms.Api
dotnet user-secrets set "WarehouseTestAccounts:NVKhoTong:Password" "<NVKhoTong-password>" --project CommercialWms.Api
dotnet user-secrets set "WarehouseTestAccounts:QLKhoTong:Password" "<QLKhoTong-password>" --project CommercialWms.Api
```

Provisioning is a separate, explicit command; enabling Quick Login does not create or modify database records on API startup:

```powershell
dotnet run --project CommercialWms.Api --launch-profile http -- --provision-demo-logins --confirm-demo-database WareHouse
```

The provision command only accepts Development, the exact SQL Server `localhost\SQL2022`, and database `WareHouse`; it requires the explicit database confirmation above and the P1 migration to already be applied. It creates exactly four accounts through ASP.NET Core Identity, hashing passwords, and does not reset existing passwords, remove roles, or create Identity roles. The Admin role must already exist. Manager, Staff, and QualityControl receive only their respective active warehouse assignments; valid demo central/branch warehouses and employee records are added when absent. Changes are transactional. The legacy demo credential endpoint remains separate from the central-warehouse quick-login endpoint described above.

### Central warehouse receiving test accounts

The receiving workflow has two warehouse-scoped accounts: `NVKhoTong` (Staff) and `QLKhoTong` (Manager). They receive no system roles. The provisioning command associates each account with the existing active central warehouse, creates only the linked employee records when missing, hashes passwords through ASP.NET Core Identity, and does not reset an existing password. The current schema has no forced-first-login password-change flag.

The reviewed migration `20261217144814_CentralWarehouseReceiptApproval` adds only the `PendingApproval` and `Returned` values to the existing goods-receipt status check constraint. It has been generated and its SQL reviewed, but **has not been applied**. Do not apply it or provision accounts until the database owner authorizes the pending migrations and confirms the target is `WareHouse`.

After that authorization, configure unique initial passwords outside Git and apply the reviewed migrations manually:

```powershell
dotnet user-secrets set "WarehouseTestAccounts:NVKhoTong:Password" "<strong-unique-password>" --project CommercialWms.Api
dotnet user-secrets set "WarehouseTestAccounts:QLKhoTong:Password" "<different-strong-unique-password>" --project CommercialWms.Api
dotnet ef database update --project CommercialWms.Api\CommercialWms.Api.csproj --startup-project CommercialWms.Api\CommercialWms.Api.csproj
dotnet run --project CommercialWms.Api\CommercialWms.Api.csproj -- --provision-central-warehouse-accounts --confirm-central-warehouse-database WareHouse
```

The provisioning command is Development-only, requires the configured SQL Server `localhost\SQL2022` / `WareHouse` target and all migrations to be applied, and is transactional. It refuses conflicting account/employee/warehouse assignments and never grants the system `Admin` or `SystemAdmin` roles. Initial credentials must be delivered through an approved private channel; no credentials are checked into the repository.

### Centralized functional permissions

Functional permissions are independent of Identity system roles and warehouse-assignment roles. The `FunctionalPermissionManagement` migration creates the permission catalog, role grants, and per-account allow/deny overrides; it is generated but **has not been applied**. Only the reserved `VanCoAdmin` SystemAdmin identity can manage permissions at `/system-admin/functional-permissions`. Role grants are the defaults, account overrides take precedence, and removing an account override restores inheritance. Every catalog, role-grant, and account-override change is written to `AuditLogs`.

The API enforces mapped permissions for business controller actions and denies unmapped API endpoints by default. Login/session and protected permission-management endpoints are excluded from functional permission evaluation; their existing authentication/role protections remain in force. Existing warehouse-scope authorization still applies independently. New API actions can be registered with a stable permission code and exact controller/action mapping in the management page. Do not apply the generated migration until the database owner authorizes it.

## Restore, build, and run

From the workspace root:

```powershell
dotnet restore CommercialWms.Api\CommercialWms.Api.csproj
dotnet build CommercialWms.Api\CommercialWms.Api.csproj
dotnet run --project CommercialWms.Api\CommercialWms.Api.csproj --launch-profile http
```

The HTTP launch profile listens at `http://localhost:5206`. Use the URL printed by `dotnet run` if the port is changed.

## Implemented APIs

All API responses use request/response DTOs rather than returning EF entities directly.

### Products — `/api/products`

| Method | Route | Behavior |
| --- | --- | --- |
| GET | `/api/products` | List products |
| GET | `/api/products/{id}` | Product detail |
| POST | `/api/products` | Create; validates references and rejects duplicate SKU/barcode |
| PUT | `/api/products/{id}` | Update |
| DELETE | `/api/products/{id}` | Delete only when no dependent records reference the product |

Create and update requests require `sku`, `productName`, and an existing `categoryId`. `brandId`, `barcode`, and `description` are optional. A provided brand must exist; creating a product with an inactive brand is rejected. Create defaults `isPerishable` and `isActive` to `true` when omitted. Duplicate SKU/barcode returns `409 Conflict`; invalid input or references return `400 Bad Request`.

### Product categories — `/api/categories`

| Method | Route | Behavior |
| --- | --- | --- |
| GET | `/api/categories` | List categories |
| GET | `/api/categories/{id}` | Category detail |
| POST | `/api/categories` | Create category |
| PUT | `/api/categories/{id}` | Update category |
| DELETE | `/api/categories/{id}` | Delete only when no products or child categories reference it |

Category codes are required and unique. Category names are required and limited to 100 characters. A parent category must exist and cannot be the category itself.

### Brands — `/api/brands`

| Method | Route | Behavior |
| --- | --- | --- |
| GET | `/api/brands` | List brands |
| GET | `/api/brands/{id}` | Brand detail |
| POST | `/api/brands` | Create brand |
| PUT | `/api/brands/{id}` | Update brand |
| DELETE | `/api/brands/{id}` | Delete only when no products reference it |

Brands require an existing `countryId`. The database enforces uniqueness for `(BrandName, CountryId)`; SQL Server collation controls case sensitivity. Deactivating a brand does not alter existing products.

### Suppliers and contacts

| Method | Route | Behavior |
| --- | --- | --- |
| GET | `/api/suppliers` | List suppliers |
| GET | `/api/suppliers/{id}` | Supplier detail |
| POST | `/api/suppliers` | Create supplier |
| PUT | `/api/suppliers/{id}` | Update supplier |
| PATCH | `/api/suppliers/{id}/status` | Activate/deactivate supplier |
| GET | `/api/suppliers/{id}/products` | List linked products |
| POST | `/api/suppliers/{id}/products` | Link product and manufacturer |
| PUT | `/api/suppliers/{id}/products/{productId}` | Update link; provide `manufacturerId` when needed |
| DELETE | `/api/suppliers/{id}/products/{productId}` | Remove link only when purchase history permits |
| GET | `/api/suppliers/{supplierId}/contacts` | List supplier contacts |
| POST | `/api/suppliers/{supplierId}/contacts` | Create contact |
| PUT | `/api/suppliers/{supplierId}/contacts/{contactId}` | Update contact |
| DELETE | `/api/suppliers/{supplierId}/contacts/{contactId}` | Delete contact |

Supplier-product links are unique by supplier, product, and manufacturer. The existing schema has no supplier-product current-price column; the API does not invent one. Purchase-order and purchase-price-history values remain separate.

## Project structure

```text
CommercialWms.Api/
  Contracts/       Request and response DTOs grouped by API
  Controllers/     Catalog, warehouse administration, authentication, and operations APIs
  Data/
    Configurations/ Fluent API configuration for the entities
    Migrations/     EF Core migration, model snapshot, review script
    Seeds/          Data-only sample/recovery scripts
  Entities/         EF Core entities
  Properties/       Local launch profiles
  Program.cs        API and SQL Server dependency setup
  appsettings*.json Local application settings
README.md
databaseA.sql      Provided schema reference; not the application database target
global.json        .NET SDK selection
dotnet-tools.json  Local EF CLI tool manifest
```

The source SQL baseline contains 56 entities and matching Fluent API configurations; additional authorization, Request, and operational workflow tables are represented by their own entities/configurations. `CommercialWmsDbContext` discovers configurations from the project assembly. The model contains stable reference seeds for Countries, Currencies, Units, and CustomerTypes; transactional records are not seeded by the model.

## Handoff status

- **Implemented:** EF Core schema model, catalog/supplier APIs, JWT/Identity authentication, employee/account/role and warehouse assignment management, and warehouse-scoped authorization.
- **Implemented in source:** Request lifecycle and history; Purchase Order → Goods Receipt → check-in/QC/posting; SalesOrder approval/reservation/QC/shipment; ExternalDispatch approval/reservation/QC/shipment/delivery; inventory and audit ledger updates.
- **Pending:** P1, P2, M1, and P3 migrations require review and explicit approval before application to any database. No migration was applied as part of this implementation. Request approval/start still does not post inventory; only dedicated physical dispatch/receipt workflows post stock movements.
- **Verified in this workspace:** `.NET 10.0.401`; `dotnet restore` and `dotnet build`; Products CRUD over HTTP using temporary test data that was removed afterward; Categories, Brands, and Products list GET endpoints against `WareHouse`.
- **Not covered by the current handoff verification:** full HTTP mutation testing for Categories, Brands, Suppliers, and supplier contacts; purchase-order, receiving, inventory, sales, delivery, returns, payments, stock-count, and system-management APIs.
- **Database:** the configured Code First target is `WareHouse`. API smoke tests use GET only; migrations and seed scripts are not run automatically.

Review the resolved connection string and `.gitignore` before preparing a commit. Do not commit `bin/`, `obj/`, `databaseA.sql`, local `appsettings*.json`, secret files, credentials, or personal connection settings.
