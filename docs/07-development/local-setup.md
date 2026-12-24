# Local setup

You need the .NET 10 SDK, Node.js 22 and PostgreSQL 16.

## Backend

1. `createdb qrmanager`
2. In `backend/`, copy `env.development.example` to `env.development`. Set the connection string, `Jwt__Secret` (32 characters or more) and `DevAuth__Password`.
3. `dotnet run --project QrManager.API --launch-profile http`

The API runs on http://localhost:5280 and creates its tables on the first start. API reference: http://localhost:5280/scalar.
Without a mail server, emails such as the sign-up link are written to the API log.

## Frontend

In `frontend/`: `npm ci`, then `npm run dev`. Open http://localhost:3000. Calls to `/api` go to `API_PROXY_TARGET`, by default http://localhost:5280.

Sign in as `admin@qrmanager.local` with your `DevAuth__Password`. This demo owner has the Professional plan and the Platform pages.

## Database tests

```bash
psql -d qrmanager -v app_password="'local'" -f backend/database/roles/create_app_role.sql
export QRMANAGER_TEST_POSTGRES="Host=localhost;Database=qrmanager;Username=qrmanager_app;Password=local"
dotnet test backend/QrManager.slnx
```

They add two test organizations, so use a database you can drop.

## Scanning from a phone

A phone can't open `localhost`. Set `App__ShortLinkBaseUrl` to your computer's address on the network, such as `http://192.168.1.20:5280/r`, start the API with `--urls http://0.0.0.0:5280`, and create a new code.
