# AI Mock Interview

AI Mock Interview is a web app for practising job interviews with an AI interviewer. It is built with an ASP.NET Core Web API (.NET 10), a React + TypeScript frontend, and PostgreSQL. So far it has sign-in with Google or email and password, a code by email for every password login, resume upload with text extraction, and timed mock interviews: the AI analyzes the resume for a job title, asks up to 10 matching questions, with follow-ups that depend on the answers, and evaluates them.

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

## Gemini API key

The resume analysis and the questions come from Google's Gemini API:

1. Open [Google AI Studio](https://aistudio.google.com/apikey), sign in and click **Create API key**.
2. Store the key with user secrets. This prompts for it, so it doesn't end up in your shell history:

   ```bash
   read -rsp "Gemini API key: " KEY && echo && printf '{"Llm:ApiKey":"%s"}' "$KEY" \
     | dotnet user-secrets set --project backend/MockInterview.Api > /dev/null; unset KEY
   ```

Never commit the key or put it in the frontend. Without a key the rest of the app works, and creating an interview returns a clear error. The model is set by `Llm:Model` in `appsettings.json`.

**Privacy:** resume text is sent to Google. Requests use `store: false`, so they aren't kept as stored interactions, but Google states that content sent on the free tier is [used to improve its products](https://ai.google.dev/gemini-api/docs/pricing). Use the paid tier, or a resume without real personal data, if that matters to you.

## Running locally

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download), [Node.js](https://nodejs.org) 24+, and Docker with Compose.

Commands use bash and start from the repository root.

1. **Create your `.env`** and change `POSTGRES_PASSWORD` in it (letters and digits only, since it is also used in the connection string):

   ```bash
   cp .env.example .env
   ```

2. **Start Postgres and Mailpit** (which catches the emails the app sends):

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

### Reading emails

In development nothing is really emailed: Mailpit catches every message. Read them at http://localhost:8025 (in Codespaces, open the forwarded URL for port 8025).

To use a real mail server, set `Email:Host`, `Email:Port` and `Email:From`. They are only set in `appsettings.Development.json`, and the API doesn't start without them. SMTP logins (user name and password) are not supported yet.

### Using user secrets for the connection string

To avoid loading `.env` in every terminal, store the connection string once with user secrets:

```bash
cd backend
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=mockinterview;Username=mockinterview;Password=<your password>" --project MockInterview.Api
```

### Tests

The tests don't send email, but use the real database, so Postgres must be running with migrations applied, and the connection string set (through `.env` or user secrets). They don't need a Google client ID or a Gemini API key, and never call the real AI service:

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

Users sign in with Google or with an email address and password. Either way the API sets a session cookie (`HttpOnly`, `Secure`, `SameSite=Strict`, 7 days). Nothing is stored in `localStorage`.

| Endpoint | Result |
| --- | --- |
| `POST /api/auth/register` | Starts a sign-up with `{ name, email, password }`: emails a code and returns `{ codeRequired, purpose: "verifyEmail", maskedEmail }` |
| `POST /api/auth/login` | Checks `{ email, password }`, emails a code and returns the same with purpose `"login"`; on a remembered device, signs in and returns the user |
| `POST /api/auth/code/verify` | Finishes either one with `{ code, rememberDevice }` and returns the user; 401 if the code is wrong, 410 if it expired |
| `POST /api/auth/code/resend` | Emails a new code, at most once a minute; 204, or 410 if there is nothing to finish |
| `POST /api/auth/devices/forget` | Forgets all remembered devices of the user; 204 |
| `POST /api/auth/google` | Signs in with `{ idToken }`, without a code; 401 if the token is invalid, 403 if Google hasn't verified the email |
| `GET /api/auth/me` | The current user, or 401 |
| `POST /api/auth/logout` | Ends the session; 204 |

- Accounts are only created once the emailed code is entered, so every email address is verified. Signing in with Google links to an existing account with the same email.
- Signing up with an email that already has an account gets the same response, and the owner gets an email about it instead of a code. Nobody can find out this way who has an account.
- Passwords and emailed codes are stored only as Argon2id hashes. Codes expire after 10 minutes, work once, and stop working after 5 tries.
- With `rememberDevice`, the browser gets a random token in a `device` cookie and skips the code for 30 days. Only the token's hash is stored. Code that changes a password must also call `RememberedDevices.ForgetAllAsync`.
- `register`, `login`, `code/verify` and `code/resend` each allow 5 requests per minute per IP address. Behind a reverse proxy (including the Vite dev server) everyone shares the proxy's address, so a deployment needs ASP.NET Core's forwarded headers middleware.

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

## Interviews

| Endpoint | Result |
| --- | --- |
| `POST /api/interviews` | Creates an interview from `{ "resumeId": "...", "jobTitle": "..." }`; 201 |
| `GET /api/interviews` | The user's interviews, newest first, with status and score |
| `GET /api/interviews/{id}` | The status and the resume analysis, but no questions |
| `GET /api/interviews/{id}/current` | The current question, whether it is a follow-up (`isFollowUp`), and the seconds left; the first call starts its clock |
| `POST /api/interviews/{id}/answers` | Answers the current question with `{ "order": 1, "text": "..." }`; 409 for any other question. Waits for the decision about a follow-up |
| `GET /api/interviews/{id}/results` | Scores, feedback and key answers, with `topicIndex` (from 0) and `isFollowUp` for every question; 409 until the interview is completed |
| `POST /api/interviews/{id}/retry-evaluation` | Starts a failed evaluation again; 204 |

Creating an interview makes two AI calls: one analyzes the resume for the job title, the other plans 7 topics from that analysis, each with a main question. The output is validated, and an invalid answer is retried once before the API returns 502. If the AI service can't be used, it returns 503.

Each user can create 5 interviews per 24 hours (429 after that). Attempts where the AI service was unavailable don't count; attempts where it returned unusable output twice do.

### Answering

The server decides which question is current. Questions are handed out one at a time, can't be skipped, and are answered once. The time limit is `Interview:SecondsPerQuestion` in `appsettings.json` (default 120). It counts from when the question was first shown, also while the page is closed. Answers that arrive more than 10 seconds late are saved and evaluated, but marked as timed out. Blank answers are only accepted once the time is up, and score 0.

### Follow-up questions

After an answer, the AI decides whether to ask a follow-up or go to the next topic. There is at most 1 follow-up per topic and 3 per interview, so an interview has 7 to 10 questions. `questionCount` is the most questions the interview can still end up with, so it can drop along the way.

The server enforces these limits, whatever the AI returns. It doesn't ask the AI when no follow-up is possible: after a follow-up, after the third one, or after a blank answer. If the AI returns something invalid, is unavailable or takes over 20 seconds, the interview goes to the next topic.

The answer is saved before the AI is asked. If the next question is requested in the meantime (for example from a second tab), the interview moves on without a follow-up.

Status: `ready` → `inProgress` → `evaluating` → `completed`, or `evaluationFailed` if the AI service kept failing.

### Evaluation

Each topic is evaluated in the background once it is finished. The main question and its follow-up are evaluated together, so the follow-up answer can raise or lower the main question's score, but both get their own score. After the last topic, another AI call writes the summary; its overall score is kept within 1 point of the average, in which every topic counts the same. If the AI service is unavailable, the evaluation is tried again after the waiting times in `Interview:EvaluationRetrySeconds`. Evaluations interrupted by a restart continue when the API starts. This assumes a single API instance.

### Prompts

The prompts are in `backend/MockInterview.Api/Prompts`, three files each: `.system.txt` (instructions), `.input.txt` (the data) and `.schema.json` (the output format). They are read on every request, so edits apply without a restart. `{{name}}` placeholders are filled in by the API.

Resume text, job title, analysis and answers are untrusted. Keep them inside their `<...-{{boundary}}>` tags: the boundary is random for every request, so the text can't close its own tag, and the instructions tell the model to treat the contents as data only.

## Folder structure

```
.
├── backend/
│   ├── MockInterview.slnx          # Solution
│   ├── dotnet-tools.json           # Pins the dotnet-ef CLI
│   ├── MockInterview.Api/          # Web API
│   │   ├── Program.cs              # Configuration, cookies, CORS and health endpoint
│   │   ├── Auth/                   # Sign-in, emailed codes, remembered devices and rate limit
│   │   ├── Email/                  # IEmailSender, SMTP and the sign-in emails
│   │   ├── Interviews/             # Interview endpoints, AI output validation and background evaluation
│   │   ├── Llm/                    # ILlmClient, the Gemini client and prompt loading
│   │   ├── Prompts/                # Prompts and output schemas
│   │   ├── Resumes/                # Resume endpoints, text extraction and file name cleanup
│   │   └── Data/                   # DbContext, entities and migrations
│   └── MockInterview.Api.Tests/    # xUnit tests
├── frontend/
│   ├── src/                        # React app
│   └── vite.config.ts              # Vite, Tailwind and the /api proxy
├── docker-compose.yml              # Postgres and Mailpit
└── .env.example                    # Template for .env
```
