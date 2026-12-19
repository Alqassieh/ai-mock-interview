# AI Mock Interview

AI Mock Interview is a web app for practising job interviews with an AI interviewer. It is built with an ASP.NET Core Web API (.NET 10), a React + TypeScript frontend, and PostgreSQL. So far it has Google sign-in with a cookie session, resume upload with text extraction, and a health check that verifies the database connection. The AI and interview features are not implemented yet.

## Google Cloud setup

Sign-in needs a Google OAuth client ID (free, one-time):

1. Open the [Google Cloud Console](https://console.cloud.google.com/) and create or select a project.
2. Open **Google Auth Platform** and, if prompted, click **Get started**. Enter an app name and support email, choose **External** as the audience, and finish.
3. Under **Audience**, while the app is in *Testing*, add the Google accounts that will sign in as **Test users**.
4. Under **Clients**, click **Create client** and choose **Web application**.
5. Under **Authorized JavaScript origins**, add every origin you open the app from, with no path or trailing slash:
   - `http://localhost:5173` and `http://localhost`
   - In GitHub Codespaces, also the forwarded URL. Print it with:

     ```bash
     echo "https://${CODESPACE_NAME}-5173.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN}"
     ```

   Leave **Authorized redirect URIs** empty; this flow doesn't use them.
6. Click **Create** and copy the **Client ID** (it ends in `.apps.googleusercontent.com`). The client secret is not needed. Changes to origins can take from a few minutes to a few hours to apply.

Every codespace has its own URL, so a new codespace needs its own origin added.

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

3. **Set the Google client ID** for the backend and the frontend (the same value for both):

   ```bash
   CLIENT_ID="<your client ID>"
   dotnet user-secrets set "Google:ClientId" "$CLIENT_ID" --project backend/MockInterview.Api
   echo "VITE_GOOGLE_CLIENT_ID=$CLIENT_ID" > frontend/.env.local
   ```

4. **Apply migrations and start the API** on http://localhost:5080:

   ```bash
   set -a; source .env; set +a   # exports ConnectionStrings__Default
   cd backend
   dotnet tool restore
   dotnet restore
   dotnet ef database update --project MockInterview.Api
   dotnet run --project MockInterview.Api
   ```

5. **Start the frontend** in a second terminal, then open http://localhost:5173 (in Codespaces, open the forwarded URL for port 5173 instead):

   ```bash
   cd frontend
   npm install
   npm run dev
   ```

Restart the API after changing user secrets, and Vite after changing `.env.local`; both read them only at startup.

The Vite dev server proxies `/api` to the API, so the browser makes no cross-origin requests in development.

### Using user secrets for the connection string

To avoid loading `.env` in every terminal, store the connection string once with user secrets:

```bash
cd backend
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=mockinterview;Username=mockinterview;Password=<your password>" --project MockInterview.Api
```

### Tests

The tests use the real database, so Postgres must be running with migrations applied, and the connection string set (through `.env` or user secrets). They don't need a Google client ID:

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

## Authentication

The frontend gets an ID token from Google and posts it to the API, which verifies it and sets a session cookie (`HttpOnly`, `Secure`, `SameSite=Strict`, 7 days). Nothing is stored in `localStorage`.

| Endpoint | Result |
| --- | --- |
| `POST /api/auth/google` | Signs in with `{ "idToken": "..." }`; returns the user, or 401 if the token is invalid |
| `GET /api/auth/me` | The current user, or 401 |
| `POST /api/auth/logout` | Ends the session; 204 |

Safari does not accept `Secure` cookies on `http://localhost`, so use Chrome, Edge or Firefox there.

## Resumes

Signed-in users can upload resumes as PDF or DOCX, up to 5 MB. The API checks the type from the file's content, extracts the text in memory, and stores only the text (at most 20,000 characters) and a sanitized file name. The original file is never written to disk. Scanned PDFs without selectable text are rejected.

| Endpoint | Result |
| --- | --- |
| `POST /api/resumes` | Uploads a resume (multipart field `file`); 201, or 400/413 with the reason in `detail` |
| `GET /api/resumes` | The user's resumes, newest first, without their text |
| `GET /api/resumes/{id}` | One resume with its text |
| `DELETE /api/resumes/{id}` | Deletes a resume; 204 |

All of them return 401 without a session. Another user's resume returns 404, the same as one that doesn't exist.

## Folder structure

```
.
├── backend/
│   ├── MockInterview.slnx          # Solution
│   ├── dotnet-tools.json           # Pins the dotnet-ef CLI
│   ├── MockInterview.Api/          # Web API
│   │   ├── Program.cs              # Configuration, session cookie, CORS and health endpoint
│   │   ├── Auth/                   # Google token verification and auth endpoints
│   │   ├── Resumes/                # Resume endpoints, text extraction and file name cleanup
│   │   └── Data/                   # DbContext, entities and migrations
│   └── MockInterview.Api.Tests/    # xUnit tests
├── frontend/
│   ├── src/                        # React app
│   └── vite.config.ts              # Vite, Tailwind and the /api proxy
├── docker-compose.yml              # Postgres
└── .env.example                    # Template for .env
```
