
1. Install .NET 10 SDK — verify: dotnet --version → 10.x (https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
2. Install & start Docker Desktop — required (Aspire runs Postgres, Redis, RabbitMQ as containers). The app won't start unless Docker is running.

Setup

3. Trust the HTTPS dev cert (one time):
dotnet dev-certs https --trust
4. Build fix (already in the repo): src/Identity.API/libman.json — the jQuery entry uses "provider": "jsdelivr" instead of cdnjs.
  - Without it the build fails with: LIB002 ... jquery@3.6.3 could not be resolved by the "cdnjs" provider.

Run

5. From the repo root (...\eShop):
dotnet run --project src/eShop.AppHost/eShop.AppHost.csproj
  - First run pulls Docker images → takes a few minutes.
  - Keep this terminal open while using the app; Ctrl-C to stop.
6. Open the Aspire dashboard — find this line in the console and open the URL:
Login to the dashboard at https://localhost:19888/login?t=<token>
6. Wait for all services (identity-api, catalog-api, basket-api, ordering-api, webapp, redis, eventbus, postgres, …) to show Running / Healthy.
7. Open the storefront — in the dashboard, click the webapp endpoint ("Online Store").
