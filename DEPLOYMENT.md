# Deploy StockPilot

Deploy the React build and ASP.NET Core API together on an Azure App Service configured for .NET 8. Both share an origin, and the API connects to Azure SQL Database. Use a test App Service and disposable database for the first deployment check.

## Provision and configure

- Create or select a .NET 8 App Service with HTTPS-only enabled and an Azure SQL database.
- Give the App Service and the migration operator a network path to SQL. Give the migration identity schema permissions and use an application identity without schema modification permissions for normal traffic.
- Set App Service application settings using Azure Key Vault references for secrets. Use the following keys.

  | Setting | Value |
  | --- | --- |
  | ConnectionStrings__Inventory | Azure SQL connection string using encrypted transport and certificate validation |
  | Auth__SigningKey | New randomly generated secret of at least 32 bytes |
  | ASPNETCORE_ENVIRONMENT | Production |

- From an operator terminal with SQL access, supply a migration connection string via ConnectionStrings__Inventory and run the migration command. Then set Bootstrap__Login and Bootstrap__Password in the same process, create the first administrator, and clear the bootstrap values. Never place the bootstrap password in the App Service settings.

~~~powershell
dotnet run --project api -- migrate
dotnet run --project api -- create-admin
~~~

## Package and upload

Install Azure CLI and authenticate to the intended subscription. Set STOCKPILOT_RESOURCE_GROUP and STOCKPILOT_APP to the existing Azure resource names. Run these commands from the repository root.

~~~powershell
pwsh -File scripts/package.ps1
az webapp deploy --resource-group $env:STOCKPILOT_RESOURCE_GROUP --name $env:STOCKPILOT_APP --src-path artifacts/stockpilot.zip --type zip
~~~

The site is served from the App Service HTTPS hostname, relative API paths use /api, and /health checks database reachability. Frontend configuration does not carry database credentials or the signing key.

## Verify the deployment

Open the HTTPS site, confirm /health returns HTTP 200, then sign in as the administrator. Use a disposable SQL database when running the smoke test because it records stock movements and creates a staff account. Set STOCKPILOT_URL, STOCKPILOT_TEST_LOGIN, STOCKPILOT_TEST_PASSWORD, and STOCKPILOT_TEST_DISPOSABLE=yes in an operator shell and run node scripts/smoke.mjs. Verify the browser shows the balances and movement entries after sign-in.

See Microsoft's [App Service and Azure SQL deployment guide](https://learn.microsoft.com/en-us/azure/app-service/tutorial-dotnetcore-sqldb-app).
