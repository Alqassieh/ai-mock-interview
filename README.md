# AI Mock Interview

AI Mock Interview is a web app for practising job interviews with an AI interviewer. It is built with an ASP.NET Core Web API (.NET 10), a React + TypeScript frontend, and PostgreSQL. The repository currently contains only the project skeleton: a health endpoint that checks the database connection and a page that displays the result. Authentication, AI and interview features are not implemented yet.

## Running locally

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download), [Node.js](https://nodejs.org) 24+, and Docker with Compose.

Commands use bash and start from the repository root.

1. **Create your `.env`** and change `POSTGRES_PASSWORD` in it (letters and digits only, since it is also used in the connection string):

   ```bash
   cp .env.example .env
   ```

2. **Start Postgres:**

   ```bash
   docker compose up -d --wait
   ```

3. **Apply migrations and start the API** on http://localhost:5080:

   ```bash
   set -a; source .env; set +a   # exports ConnectionStrings__Default
   cd backend
   dotnet tool restore
   dotnet restore
   dotnet ef database update --project MockInterview.Api
   dotnet run --project MockInterview.Api
   ```

4. **Start the frontend** in a second terminal, then open http://localhost:5173:

   ```bash
   cd frontend
   npm install
   npm run dev
   ```

The Vite dev server proxies `/api` to the API, so the browser makes no cross-origin requests in development.

### Using user secrets instead

To avoid loading `.env` in every terminal, store the connection string once with user secrets:

```bash
cd backend
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=mockinterview;Username=mockinterview;Password=<your password>" --project MockInterview.Api
```

### Tests

The test uses the real database, so Postgres must be running and the connection string set (through `.env` or user secrets):

```bash
set -a; source .env; set +a
dotnet test backend
```

### Adding a migration

```bash
set -a; source .env; set +a
cd backend
dotnet tool restore
dotnet restore
dotnet ef migrations add <Name> --project MockInterview.Api --output-dir Data/Migrations
```

### Stopping Postgres

`docker compose down` keeps the data; `docker compose down -v` deletes it.

## Folder structure

```
.
├── backend/
│   ├── MockInterview.slnx          # Solution
│   ├── dotnet-tools.json           # Pins the dotnet-ef CLI
│   ├── MockInterview.Api/          # Web API
│   │   ├── Program.cs              # Configuration, CORS and endpoints
│   │   └── Data/                   # DbContext and migrations
│   └── MockInterview.Api.Tests/    # xUnit tests
├── frontend/
│   ├── src/                        # React app
│   └── vite.config.ts              # Vite, Tailwind and the /api proxy
├── docker-compose.yml              # Postgres
└── .env.example                    # Template for .env
```
