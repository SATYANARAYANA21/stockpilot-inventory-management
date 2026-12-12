<div align="center">
  <img src="web/public/mark.svg" width="76" height="76" alt="StockPilot logo">

  <h1>StockPilot</h1>
  <p><strong>Smart Inventory Management System</strong></p>
  <p>Inventory visibility. Reliable stock operations.</p>

  <a href="https://github.com/SATYANARAYANA21/stockpilot-inventory-management/actions/workflows/verify.yml"><img alt="GitHub Actions Verify" src="https://github.com/SATYANARAYANA21/stockpilot-inventory-management/actions/workflows/verify.yml/badge.svg?branch=main"></a>
  <a href="#technology-stack"><img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet&amp;logoColor=white"></a>
  <a href="#technology-stack"><img alt="SQL Server" src="https://img.shields.io/badge/Database-SQL%20Server-A91D22"></a>

  <p><a href="#product-preview">Product preview</a> · <a href="#run-locally">Run locally</a> · <a href="#api-reference">API</a> · <a href="DEPLOYMENT.md">Deployment</a></p>
</div>

StockPilot gives warehouse teams one place to see stock by location, record receipts and withdrawals, and review the movement history. Administrators manage the product catalog, warehouses, and staff access. Employees handle day-to-day stock operations.

## Product preview

<p align="center">
  <img src="docs/screenshots/dashboard.png" width="1080" alt="StockPilot dashboard showing product and warehouse counts, low-stock items, and recent stock movements">
</p>

*Actual StockPilot dashboard captured against a disposable SQL Server database using sample inventory.*

<details>
<summary>See the inventory workspace</summary>

![StockPilot inventory workspace with the stock movement form and balances by warehouse](docs/screenshots/inventory.png)

</details>

## What StockPilot solves

A shared quantity in a spreadsheet can hide where stock is held and which movement changed it. StockPilot tracks balances separately for each product and warehouse. Each recorded movement captures the quantity, resulting balance, timestamp, and staff account. The dashboard shows balances that have reached their reorder point.

## Features

| Workflow | What you can do |
| --- | --- |
| **Dashboard** | See product and warehouse counts, low-stock balances, and recent activity. |
| **Products and warehouses** | Search records by name or code. Administrators can create, edit, and delete unused records. |
| **Stock operations** | Record stock in or out for a selected product and warehouse. The API rejects withdrawals that exceed the available balance. |
| **Low-stock alerts** | See balances at or below the product's reorder point. |
| **Movement history** | Review the latest 100 entries, including who recorded each change and the resulting balance. |
| **Staff accounts** | Sign in with an Admin or Employee account. Administrators can create accounts from User Management. |

### Admin and Employee permissions

| Action | Admin | Employee |
| --- | :---: | :---: |
| View products, warehouses, balances, alerts, and movement history | ✓ | ✓ |
| Record stock in and out | ✓ | ✓ |
| Create, edit, or delete unused products and warehouses | ✓ | — |
| Create staff accounts | ✓ | — |

## Technology stack

| Layer | Technology |
| --- | --- |
| Web | ![React](https://img.shields.io/badge/React-19-087EA4?logo=react&logoColor=white) ![Vite](https://img.shields.io/badge/Vite-8-646CFF?logo=vite&logoColor=white) |
| API | ![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-8-512BD4?logo=dotnet&amp;logoColor=white) |
| Data | ![Entity Framework Core](https://img.shields.io/badge/EF%20Core-8-512BD4) ![SQL Server](https://img.shields.io/badge/SQL%20Server-Database-A91D22) |
| Verification | ![GitHub Actions](https://img.shields.io/badge/GitHub%20Actions-CI-2088FF?logo=githubactions&logoColor=white) |

## Architecture

~~~mermaid
flowchart LR
    Browser["Staff browser"]
    subgraph App["Production App Service · one HTTPS origin"]
        Web["React dashboard"]
        API["ASP.NET Core API"]
        EF["Entity Framework Core"]
        Web -->|"Same-origin /api requests"| API
        API --> EF
    end
    DB[("SQL Server / Azure SQL")]
    Browser -->|"HTTPS"| Web
    EF -->|"Catalog, balances, movements, accounts"| DB
~~~

The API checks each request against the user's role. A SQL Server transaction updates the balance and records the corresponding movement together. Database constraints protect inventory balances and movement history.

### Project structure

~~~text
stockpilot-inventory-management/
├── api/                      ASP.NET Core API, EF Core model and migration, authentication
├── web/                      React dashboard, Vite configuration, and static assets
├── scripts/
│   ├── package.ps1           Build the combined Azure deployment ZIP
│   └── smoke.mjs             Exercise the API against a disposable database
├── .github/workflows/
│   └── verify.yml            Build and verify workflows against SQL Server
└── DEPLOYMENT.md             Azure setup, application settings, and production checks
~~~

## Run locally

Install **Node.js 22.12 or newer**, the **.NET 8 SDK**, and **SQL Server**. The PowerShell example uses SQL Server Express LocalDB on Windows. For a different SQL Server instance, supply its connection string using the same environment variable.

### 1. Clone the repository and migrate the database

~~~powershell
git clone https://github.com/SATYANARAYANA21/stockpilot-inventory-management.git
cd stockpilot-inventory-management

$env:ConnectionStrings__Inventory = 'Server=(localdb)\MSSQLLocalDB;Database=StockPilot;Integrated Security=true;Encrypt=true;TrustServerCertificate=true'
dotnet run --project api -- migrate
~~~

The migration creates the inventory schema. The LocalDB certificate setting above is for local development. Use encrypted transport and certificate validation in Azure.

### 2. Create the first administrator

~~~powershell
$env:Bootstrap__Login = Read-Host 'Administrator username'
$env:Bootstrap__Password = (Get-Credential -UserName $env:Bootstrap__Login -Message 'Choose a new StockPilot password').GetNetworkCredential().Password
try {
    dotnet run --project api -- create-admin
} finally {
    Remove-Item Env:Bootstrap__Login, Env:Bootstrap__Password -ErrorAction SilentlyContinue
}
~~~

Usernames use 3–64 letters, digits, periods, underscores, or hyphens. Passwords must contain 12–128 characters. Once signed in, use **User Management** to create more accounts.

### 3. Start the API and web app

In the same terminal, start the API.

~~~powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5045'
$env:Auth__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
dotnet run --project api
~~~

In a second terminal at the repository root, start the frontend.

~~~powershell
npm ci --prefix web
npm run dev --prefix web
~~~

Open [the StockPilot dashboard](http://localhost:5173) and check [API health](http://localhost:5045/health). Vite forwards `/api` and `/health` to port `5045`. Set `STOCKPILOT_API` before starting Vite to use a different development API origin.

## API reference

The web app uses relative `/api` paths. Sign-in sets a session cookie for subsequent requests.

| Method | Path | Access and purpose |
| --- | --- | --- |
| `GET` | `/health` | Public SQL connectivity check. Returns `200` when reachable or `503` when unavailable. |
| `POST` | `/api/session` | Sign in with `login` and `password`. |
| `GET`, `DELETE` | `/api/session` | Signed-in session details or sign-out. |
| `GET` | `/api/items`, `/api/warehouses` | Signed-in catalog and warehouse lists. |
| `POST` | `/api/items`, `/api/warehouses` | Admin creates a product or warehouse. |
| `PUT`, `DELETE` | `/api/items/{id}`, `/api/warehouses/{id}` | Admin updates a record or deletes an unused one. |
| `GET` | `/api/balances`, `/api/balances?low=true` | Signed-in stock balances or low-stock balances only. |
| `GET` | `/api/movements` | Signed-in movement history. |
| `POST` | `/api/movements` | Record a change using `itemId`, `warehouseId`, and a signed integer `change`. |
| `POST` | `/api/accounts` | Admin creates an account and assigns its role. |

Protected requests return `401` without a session or `403` when the role lacks permission. An excessive stock withdrawal returns `409`.

## Verification

[GitHub Actions](https://github.com/SATYANARAYANA21/stockpilot-inventory-management/actions/workflows/verify.yml) builds both projects, runs the packaged app against a disposable SQL Server container, and checks migrations, first-admin setup, sign-in, role enforcement, catalog CRUD, stock-in and stock-out, insufficient stock, low-stock alerts, and movement history.

The [smoke test](scripts/smoke.mjs) creates records and a staff account. Run it against disposable data using the settings in the [deployment guide](DEPLOYMENT.md).

## Deployment

For the PostgreSQL branch on Neon, Render and Vercel, see the [free-tier deployment guide](DEPLOYMENT-POSTGRESQL.md). The instructions below use the existing SQL Server packaging path.

For Azure, package the React build and ASP.NET Core API together. App Service serves the web app and API over the same HTTPS origin, and Azure SQL stores the inventory data.

~~~powershell
pwsh -File scripts/package.ps1
~~~

The script writes `artifacts/stockpilot.zip`. Follow the [Azure deployment guide](DEPLOYMENT.md) to configure App Service, run the migration, create the first administrator, and verify the deployment.

### Security and configuration

| Setting | Use |
| --- | --- |
| `ConnectionStrings__Inventory` | Server-side SQL Server connection string. Use separate permissions for migrations and normal application traffic where possible. |
| `Auth__SigningKey` | Server-side signing secret. Generate at least 32 random bytes. |
| `ASPNETCORE_ENVIRONMENT` | `Development` locally and `Production` on App Service. |
| `Bootstrap__Login`, `Bootstrap__Password` | Set in the operator process for first-admin creation, then clear them. |

Production session cookies use `HttpOnly`, `Secure`, and `SameSite=Strict`. The API hashes passwords using ASP.NET Core Identity, enforces roles, and rate-limits sign-in requests. Keep SQL credentials and the signing key in server-side secret configuration, preferably through Azure Key Vault references.

## Credits and provenance

StockPilot is an independent implementation of a general inventory-management specification. [Stock-Flow by Yash Barai](https://github.com/baraiyash/Stock-Flow) inspired the product concept.
