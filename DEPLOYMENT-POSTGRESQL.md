# Deploy StockPilot with Neon, Render and Vercel

Use branch `deployment/postgresql` for the public portfolio deployment. The [SQL Server setup](README.md#run-locally) and [original deployment guide](DEPLOYMENT.md) remain available. PostgreSQL starts with a fresh database. EF Core migrations create the schema and do not copy existing SQL Server data.

## Free-plan checks

- [Neon Free](https://neon.com/pricing) lists 100 compute-unit hours per project per month, 1 GB of storage per project and 5 GB of egress per project. Confirm the actual limits in the project dashboard before provisioning.
- [Render Free](https://render.com/docs/free) shares 750 running instance hours per workspace per month. An idle service sleeps after 15 minutes and can take about a minute to wake. Keep the workspace without a payment method so usage-limit behavior is suspension or disabled builds instead of overage billing.
- [Vercel Hobby](https://vercel.com/docs/plans/hobby) is for personal, non-commercial projects. Use the existing Hobby plan and decline any paid trial or feature.

## 1. Create a Neon database

Select a Free project and a region close to the Render service. Copy the direct hostname, database name, role and password into Render's secret environment configuration. The .NET connection string has this shape. Replace the placeholders in the hosting dashboard only.

~~~text
Host=<neon-direct-host>;Port=5432;Database=<database>;Username=<role>;Password=<secret>;SSL Mode=VerifyFull;Pooling=true;Minimum Pool Size=0;Maximum Pool Size=10;Timeout=30
~~~

A direct endpoint with a small client pool is sufficient for one free Render service. VerifyFull encrypts the connection and validates the server's certificate and hostname. Schema creation uses the direct endpoint. After setup, a separate app role with only the required database, schema, table and sequence permissions can use a direct or Neon pooled endpoint.

For local PostgreSQL development, set `Database__Provider=PostgreSQL` and `ConnectionStrings__Inventory` in the process environment before running the README's `migrate` and `create-admin` commands. The application's default provider is SQL Server.

## 2. Deploy the Render backend

Create a **Docker Web Service** on the **Free** instance type. Connect the repository and select branch `deployment/postgresql`. Use the repository root as its build context and `./Dockerfile` as its Dockerfile. Keep the image startup command. Set the Render health check path to `/ready`. This checks the app without repeatedly querying Neon. Use `/health` separately when testing real database connectivity.

| Environment setting | Value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Database__Provider` | `PostgreSQL` |
| `ConnectionStrings__Inventory` | The secret .NET connection string from step 1 |
| `Auth__SigningKey` | An independently generated random secret of at least 32 bytes |
| `Hosting__FrontendOrigin` | The exact Vercel production HTTPS origin, without a trailing slash. Set it before verifying browser sign-in. |

For the first deployment only, add `STOCKPILOT_INITIALIZE_DATABASE=yes`, `Bootstrap__Login`, and `Bootstrap__Password` as Render environment settings. The container applies migrations and runs first-admin setup before serving traffic. The password must be 12–128 characters. Use a strong random password saved in your password manager. Verify the migration and bootstrap status, remove the three temporary settings from Render, and redeploy. Keep the signing key stable across deploys unless intentionally rotating it.

## 3. Deploy on Vercel

Import the repository on a Hobby team, set project root to `web`, select the Vite framework, and set the production branch to `deployment/postgresql`. Set `STOCKPILOT_API_ORIGIN` to the public Render HTTPS origin, without a trailing slash. It is routing configuration and contains no secrets. Link the Vercel Hobby owner to the GitHub account that owns the repository. Git-triggered Hobby deploys require a commit recognized as coming from that owner.

The Vercel configuration forwards `/api/*` and `/health` over HTTPS to Render and serves the React SPA at its own origin. Browser requests use relative paths so the Secure, HttpOnly, SameSite=Strict session cookie belongs to the Vercel origin. API writes from other browser origins are rejected. The API's CORS configuration permits only the configured Vercel origin and listed methods and headers. Direct cross-site browser sign-in is deliberately unsupported because it depends on third-party cookies.

## 4. Verify the deployed application

Open the Vercel site and allow for Render and Neon wake-up on the first API call. Check both the Render `/health` route and Vercel's forwarded `/health` route. Sign in from the Vercel site and verify that its browser session can make authenticated requests. Check Employee restrictions, product and warehouse CRUD, stock movements, insufficient-stock rejection, alerts, and history. Run [the API smoke script](scripts/smoke.mjs) against a disposable database using the Vercel site as `STOCKPILOT_URL`. It writes test data and should not be run against an active inventory database.
