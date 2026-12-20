# Development notes

Everything you need to run the project and work on it. The [README](../README.md) has the overview.

## 1. Google sign-in

Google sign-in needs an OAuth client ID. It's free.

1. In the [Google Cloud Console](https://console.cloud.google.com/), create a project.
2. Open **Google Auth Platform**, click **Get started**, and pick **External** as the audience.
3. Under **Audience**, add your own Google account as a test user (while the app is in testing mode, only test users can sign in).
4. Under **Clients**, create a **Web application** client.
5. Under **Authorized JavaScript origins**, add every address you open the app from, with no trailing slash:
   - `http://localhost:5173`
   - in a Codespace, its forwarded URL: `echo "https://${CODESPACE_NAME}-5173.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN}"`

   Leave the redirect URIs empty. New origins can take a few minutes to start working.
6. Copy the client ID and give it to both the backend and the frontend:

```bash
CLIENT_ID="<your client ID>"
dotnet user-secrets set "Google:ClientId" "$CLIENT_ID" --project backend/MockInterview.Api
echo "VITE_GOOGLE_CLIENT_ID=$CLIENT_ID" > frontend/.env.local
```

Each new Codespace has a new URL, so it needs its own origin. Restarting the same Codespace keeps it.

## 2. Gemini API key

Create a key in [Google AI Studio](https://aistudio.google.com/apikey) and store it as a user secret. This prompts for the key so it doesn't end up in your shell history:

```bash
read -rsp "Gemini API key: " KEY && echo && printf '{"Llm:ApiKey":"%s"}' "$KEY" \
  | dotnet user-secrets set --project backend/MockInterview.Api > /dev/null; unset KEY
```

The model name is `Llm:Model` in `appsettings.json`. Without a key the app still runs, and creating an interview gives a clear error.

**Privacy:** resume text goes to Google. On Gemini's free tier, Google may use what you send to improve its products, so use the paid tier, or a resume without real personal details.

## 3. Database and email

```bash
cp .env.example .env          # change POSTGRES_PASSWORD (letters and digits only)
docker compose up -d --wait   # Postgres, and Mailpit on http://localhost:8025
```

The API reads the connection string from `.env`. Load it into each terminal with `set -a; source .env; set +a`, or store it once as a user secret:

```bash
dotnet user-secrets set "ConnectionStrings:Default" \
  "Host=localhost;Port=5432;Database=mockinterview;Username=mockinterview;Password=<your password>" \
  --project backend/MockInterview.Api
```

In development, Mailpit catches every email the app sends. To send real email, set `Email:Host`, `Email:Port` and `Email:From`. SMTP logins aren't supported yet.

`docker compose down` keeps the data. `docker compose down -v` deletes it.

## 4. Run it

```bash
cd backend
dotnet tool restore && dotnet restore
dotnet ef database update --project MockInterview.Api
dotnet run --project MockInterview.Api          # http://localhost:5080
```

```bash
cd frontend
npm install && npm run dev                      # http://localhost:5173
```

Vite proxies `/api` to the backend, so there are no cross-origin requests in development. Restart the API after changing user secrets, and Vite after changing `.env.local`.

Safari won't keep Secure cookies on `http://localhost`, so use Chrome, Edge or Firefox locally.

## Tests and migrations

```bash
set -a; source .env; set +a
dotnet test backend
```

Tests need Postgres running, but not a Google client ID or a Gemini key. They use a fake LLM client and never send email.

To add a migration:

```bash
cd backend
dotnet ef migrations add <Name> --project MockInterview.Api --output-dir Data/Migrations
```

## How things work

### Sign-in

- **Google** signs you in directly. If an account with the same email exists, it gets linked (only when Google says the email is verified).
- **Sign up** with email and password doesn't create the account right away. A 6-digit code is emailed first, and the account exists once the code is entered.
- **Log in** with a password always asks for an emailed code, unless you ticked "Remember this device" in the last 30 days.
- Signing up with an email that already has an account gives the same response as a new one, and the owner gets a heads-up email instead of a code.
- Passwords and codes are stored as Argon2id hashes. Codes expire after 10 minutes, work once, and die after 5 wrong tries.
- Sessions are HttpOnly, Secure, SameSite=Strict cookies that last 7 days.
- Register, login, verify and resend are limited to 5 requests per minute per IP. Behind a proxy (including Vite in development) everyone shares one IP, so a real deployment needs the forwarded headers middleware.
- Any future "change password" feature must also call `RememberedDevices.ForgetAllAsync`.

### Resumes

PDF or DOCX, up to 5 MB. The type is checked from the file's contents. The text is extracted in memory and only the text (up to 20,000 characters) and a cleaned-up file name are saved. Scanned PDFs without real text are rejected.

### Interviews

Creating an interview makes two AI calls: one analyzes the resume for the job, the other plans 7 topics. Each user can create 5 interviews per 24 hours.

- The server decides which question is current. You can't skip or go back, and each question is answered once.
- Each question has `Interview:SecondsPerQuestion` seconds (120 by default), counted from when it was first shown, even if the page is closed. Answers more than 10 seconds late are kept but marked as timed out.
- After an answer, the AI decides whether to follow up. There's at most 1 follow-up per topic and 3 per interview, so an interview has 7 to 10 questions. If the AI fails or takes longer than 20 seconds, the interview just moves on.
- Each topic is evaluated in the background as soon as it's done, main question and follow-up together. A final call writes the summary. If Gemini is down, evaluation retries later, and it picks up again after a restart. This assumes a single API instance.

Status goes `ready → inProgress → evaluating → completed`, or `evaluationFailed` if the AI kept failing (it can be retried).

For a job, the interview is planned from its description: 3 topics on the job's requirements, 2 connecting the resume to the job, 1 on a missing skill and 1 behavioral. The description is copied to the interview, so later changes to the posting don't matter.

### Jobs

A background service reads the public job boards (Greenhouse, Lever, Ashby) of the companies in `Data/Seed/companies.csv` once a day, at `Jobs:ScanHour` (UTC). If the API isn't running at that hour, the scan is skipped until the next day. In development, start one yourself: it takes about a minute.

- It keeps US jobs posted in the last 7 days. The US filter is an allowlist: unclear locations are left out.
- Jobs that weren't on their board for 14 days are deleted, unless an interview was made for them.
- Sponsorship, minimum years, salary and skills are found with plain rules, not AI. See the classes in `Jobs/`; `JobRuleTests` has the examples. Descriptions are untrusted, so keep the patterns simple: nested repeats can hang a scan.
- A resume's skills and years of experience are read once and saved. After changing `SkillCatalog` or `ResumeExperience`, empty the `ResumeProfiles` table and start a scan.
- The fit score is title (30), skills (45), experience (15) and sponsorship (10). Sponsorship only lowers it for people who need it. Without a searched title, the rest is scaled up to 100.
- The fit report is the only AI part. It is saved per resume and version of the posting.
- Pasted links are never requested. Only the company and posting ID are taken from them, to call the job board's API.

### Prompts

Each prompt in `backend/MockInterview.Api/Prompts` has three files: `.system.txt` (instructions), `.input.txt` (the data) and `.schema.json` (the output format). They're read on every request, so edits apply right away. Keep user data (resume, job title, answers) inside its `<...-{{boundary}}>` tags. The boundary is random per request, so the text can't close its own tag.

## API reference

All endpoints except sign-in return 401 without a session. Per user and minute, matches are limited to 60 requests, and fit reports and imports to 10 each. Another user's resume or interview returns 404.

| Endpoint | What it does |
|---|---|
| `POST /api/auth/register` | Starts a sign-up and emails a code |
| `POST /api/auth/login` | Checks the password and emails a code, or signs in on a remembered device |
| `POST /api/auth/code/verify` | Finishes sign-up or login with `{ code, rememberDevice }` |
| `POST /api/auth/code/resend` | Sends a new code (once a minute) |
| `POST /api/auth/devices/forget` | Forgets all remembered devices |
| `POST /api/auth/google` | Signs in with a Google ID token |
| `GET /api/auth/me` | The current user |
| `POST /api/auth/logout` | Signs out |
| `POST /api/resumes` | Uploads a resume (multipart field `file`) |
| `GET /api/resumes` | Your resumes, newest first |
| `GET /api/resumes/{id}` | One resume with its text |
| `DELETE /api/resumes/{id}` | Deletes a resume |
| `GET /api/jobs/matches` | Jobs ranked for a resume: `resumeId`, `title`, `postedWithinHours` (72), `needsSponsorship`, `level` (any, intern, junior, mid), `page` |
| `GET /api/jobs/{id}?resumeId` | One job with its description |
| `POST /api/jobs/{id}/fit?resumeId` | The AI's report on how the resume fits the job |
| `POST /api/jobs/import` | Adds the job behind a Greenhouse, Lever or Ashby link: `{ url }` |
| `GET /api/jobs/scan-status` | Whether a scan is running, when the last one finished and how many jobs there are |
| `POST /api/jobs/scan` | Starts a scan (development only) |
| `POST /api/interviews` | Creates an interview from `{ resumeId, jobTitle }`, `{ resumeId, jobId }` or `{ resumeId, jobTitle, jobDescription }` |
| `GET /api/interviews` | Your interviews with status and score |
| `GET /api/interviews/{id}` | Status and resume analysis |
| `GET /api/interviews/{id}/current` | The current question and seconds left |
| `POST /api/interviews/{id}/answers` | Answers the current question with `{ order, text }` |
| `GET /api/interviews/{id}/results` | Scores, feedback and model answers, once completed |
| `POST /api/interviews/{id}/retry-evaluation` | Retries a failed evaluation |
