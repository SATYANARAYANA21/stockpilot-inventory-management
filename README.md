# StockPilot — Smart Inventory Management System

StockPilot tracks products and stock by warehouse. Staff can record stock receipts and withdrawals, see balances at or below each product's reorder point, and review the latest movements. Administrators manage the catalog, warehouses, and staff accounts.

| Work | Admin | Employee |
| --- | --- | --- |
| Read products, warehouses, balances, alerts, and movement history | Yes | Yes |
| Record stock in and out | Yes | Yes |
| Create, edit, and delete unused products and warehouses | Yes | |
| Create accounts | Yes | |

## Architecture

React and Vite serve a navy-and-teal dashboard. The frontend calls an ASP.NET Core 8 API via same-origin requests. EF Core applies the SQL Server schema. A serializable transaction updates the balance and appends the movement together. The API enforces roles, and the database protects movement history and rejects negative balances. The API uses signed JWTs in HttpOnly session cookies and ASP.NET Core Identity's password hasher.

## Run locally

Install the .NET 8 SDK, Node.js 22.12 or newer, and SQL Server or SQL Server Express LocalDB for Windows. Use a fresh database. The following PowerShell commands run from the repository root.

~~~powershell
$env:ConnectionStrings__Inventory = 'Server=(localdb)\MSSQLLocalDB;Database=StockPilot;Integrated Security=true;Encrypt=true;TrustServerCertificate=true'
dotnet run --project api -- migrate

$env:Bootstrap__Login = Read-Host 'Administrator username'
$env:Bootstrap__Password = (Get-Credential -UserName $env:Bootstrap__Login -Message 'Choose a new StockPilot password').GetNetworkCredential().Password
dotnet run --project api -- create-admin
Remove-Item Env:Bootstrap__Login, Env:Bootstrap__Password

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5045'
$env:Auth__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
dotnet run --project api
~~~

Usernames may contain letters, digits, periods, underscores, or hyphens and must have 3–64 characters. Passwords must have 12–128 characters. Administrative setup is a one-time CLI command. Add additional accounts from User Management.

In another terminal run:

~~~powershell
npm ci --prefix web
npm run dev --prefix web
~~~

The frontend runs at [localhost:5173](http://localhost:5173) and Vite forwards API traffic to [localhost:5045](http://localhost:5045). Override the Vite proxy target with the process environment variable STOCKPILOT_API if needed.

## Verify and deploy

The [verification workflow](.github/workflows/verify.yml) builds both projects, starts a disposable SQL Server container, runs the migrations, and checks sign-in, role restrictions, catalog CRUD, stock changes, alerts, and embedded movement history. Use the [deployment guide](DEPLOYMENT.md) to package the app, provision the production database, and configure secrets.

## Provenance

This repository is an independent implementation against a general inventory-management specification. The inventory application concept was inspired by [Stock-Flow by Yash Barai](https://github.com/baraiyash/Stock-Flow). No upstream source, migrations, assets, documentation, seed data, or Git history are included. No license grant from the upstream project is asserted.
