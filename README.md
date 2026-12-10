# Quiz App - Backend API

[![CI](https://github.com/cleytonrs/quiz-api/actions/workflows/ci.yml/badge.svg)](https://github.com/cleytonrs/quiz-api/actions/workflows/ci.yml)

👉 **Live demo:** [quiz app](https://salmon-island-08ae0690f.3.azurestaticapps.net) · [API (Swagger)](https://quiz-api.victoriouswater-e6851186.centralus.azurecontainerapps.io/swagger)  
_First load after inactivity may take 30–60 s while the serverless API and database wake up._

REST API for a quiz application that allows users to practice programming knowledge through multiple-choice questions on various topics (HTML, CSS, JavaScript, Python, PHP, etc.).

The Angular frontend that consumes this API lives in [quiz-web](https://github.com/cleytonrs/quiz-web).

## Technology Stack

| Layer | Technology |
|-------|-----------|
| Framework | .NET 10 (LTS) / ASP.NET Core Web API |
| Database | SQL Server + Entity Framework Core |
| Authentication | ASP.NET Core Identity + JWT Bearer |
| Validation | FluentValidation |
| Documentation | Swagger / OpenAPI |
| Testing | xUnit + FsCheck (property-based testing) |

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [SQL Server](https://www.microsoft.com/sql-server) (LocalDB, Express, or Developer Edition)
- [EF Core CLI Tools](https://learn.microsoft.com/ef/core/cli/dotnet)

### Installing EF Core CLI

```bash
dotnet tool install --global dotnet-ef
```

## Configuration

### Connection String

Edit `src/QuizApp/appsettings.json` with your SQL Server connection string:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=QuizAppDb;Trusted_Connection=True;MultipleActiveResultSets=true"
  }
}
```

### JWT (Authentication)

JWT settings are in `appsettings.json`. For production, change the secret key:

```json
{
  "Jwt": {
    "Key": "YourSecretKeyHere_AtLeast32Characters!",
    "Issuer": "QuizApp",
    "Audience": "QuizApp",
    "ExpirationInMinutes": 60
  }
}
```

### CORS

The Angular frontend is allowed by default at `http://localhost:4200`:

```json
{
  "Cors": {
    "FrontendUrl": "http://localhost:4200"
  }
}
```

## Getting Started

### 1. Create the database

From the `src/QuizApp` directory:

```bash
dotnet ef migrations add InitialCreate
dotnet ef database update
```

### 2. Run the application

```bash
dotnet run --project src/QuizApp
```

The API will be available at `https://localhost:7013` (or `http://localhost:5276`).

### 3. Access Swagger

Open in your browser: `https://localhost:7013/swagger`

## Running Tests

From the repository root:

```bash
dotnet test
```

Tests include:
- **Unit tests** — Controllers, Services, Validators
- **Property-based tests (FsCheck)** — 10 correctness properties

## Project Structure

```
quiz-api/
├── QuizApp.sln
├── src/
│   └── QuizApp/
│       ├── Controllers/       # API Controllers (Auth, Quiz, Session, Dashboard)
│       ├── Data/              # DbContext and EF Core configurations
│       ├── DTOs/              # Data Transfer Objects
│       ├── Exceptions/        # Custom exceptions (404, 409, 401, 400)
│       ├── Middleware/        # Global Exception Handler
│       ├── Models/            # Domain entities
│       ├── Services/          # Service layer (business logic)
│       ├── Validators/        # FluentValidation validators
│       └── Program.cs         # Configuration and startup
└── tests/
    └── QuizApp.Tests/
        ├── Controllers/       # Controller tests
        ├── Middleware/        # Middleware tests
        ├── PropertyTests/     # Property-based tests (FsCheck)
        ├── Services/          # Service tests
        └── Validators/        # Validation tests
```

## API Endpoints

### Authentication

| Method | Route | Description | Auth Required |
|--------|-------|-------------|---------------|
| POST | `/api/auth/register` | Register a new user | No |
| POST | `/api/auth/login` | Authenticate user | No |

### Quizzes

| Method | Route | Description | Auth Required |
|--------|-------|-------------|---------------|
| GET | `/api/quizzes` | List all quizzes | No |
| GET | `/api/quizzes/{id}` | Get a quiz to play (no answer key) | No |
| GET | `/api/quizzes/{id}/admin` | Get a quiz with its answer key (for editing) | Admin |
| POST | `/api/quizzes` | Create a quiz | Admin |
| PUT | `/api/quizzes/{id}` | Update a quiz | Admin |
| DELETE | `/api/quizzes/{id}` | Delete a quiz | Admin |

### Quiz Sessions

| Method | Route | Description | Auth Required |
|--------|-------|-------------|---------------|
| POST | `/api/quizzes/{quizId}/sessions` | Start a session | No |
| POST | `/api/sessions/{sessionId}/answers` | Submit an answer | No |
| POST | `/api/sessions/{sessionId}/complete` | Complete session | No |
| GET | `/api/sessions/{sessionId}/result` | Get result | No |

### Dashboard

| Method | Route | Description | Auth Required |
|--------|-------|-------------|---------------|
| GET | `/api/dashboard` | Get user's quiz history | Yes |

## Features

- **Authentication & Registration** — JWT with Identity, minimum 8-character password
- **Quiz CRUD** — Create, read, update, and delete quizzes (restricted to the Admin role)
- **Quiz Sessions** — Start, submit answers, complete with result calculation
- **Result Calculation** — Correct answer count, elapsed time, pass/fail determination (≥70%)
- **Guest Access** — Users can take quizzes without creating an account
- **Dashboard** — Complete history of all attempts for authenticated users
- **Validation** — Each question must have exactly 4 options with exactly 1 correct
- **Error Handling** — Global middleware with consistent JSON error responses
- **Duplicate Prevention** — Cannot answer the same question twice in a session

## Security

- **Answer key never leaves the server for players** — `GET /api/quizzes/{id}` returns a player
  view without `isCorrect`; the full quiz is only available to admins.
- **Role-based authorization** — quiz management requires the `Admin` role (`AdminOnly` policy).
  The admin is the user whose e-mail is configured in `Admin__Email`, supplied as a secret
  (GitHub secret `ADMIN_EMAIL` → Container Apps secret), never committed to the repository.
- **JWT** — HMAC-SHA256, issuer/audience/lifetime validation, 1-minute clock skew, role claims;
  the API refuses to start outside Development with the default signing key.
- **Brute-force protection** — account lockout (5 failed attempts → 15 minutes) and rate limiting
  on `/api/auth/*` (10 requests/minute per client IP, `429 Too Many Requests`).
- **No account enumeration** — registration returns the same generic error whether or not the
  e-mail already exists; login returns the same error for unknown e-mail and wrong password.
- **Session ownership** — sessions started by a signed-in user can only be answered, completed and
  read by that user (others get `404`); answers must belong to the quiz of the session.
- **Input limits** — FluentValidation with maximum lengths, up to 50 questions per quiz and
  passwords up to 128 characters.
- **Hardening** — CORS restricted to the front-end origin (no credentials), security headers
  (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`), non-root container,
  errors without internal details.
- **Passwordless database (optional)** — [`deploy/azure-sql-passwordless.sh`](deploy/azure-sql-passwordless.sh)
  switches the connection to the Container App's managed identity and disables SQL authentication.
- **Supply chain** — Dependabot (NuGet, Docker, GitHub Actions), CodeQL code scanning, actions
  pinned to commit SHAs and least-privilege workflow permissions.

## Correctness Properties (Property-Based Tests)

The property IDs below match the `[Trait("Property", ...)]` tags in `tests/QuizApp.Tests/PropertyTests`.

| # | Property | Description |
|---|----------|-------------|
| 1 | Question Structure Invariant | Every question has exactly 4 options with 1 correct |
| 4 | Answer Persistence Round-Trip | Stored answers contain the exact IDs submitted |
| 5 | Elapsed Time Calculation | Elapsed time = completedAt - startedAt |
| 6 | Correct Answer Count | Correct count = number of answers where isCorrect=true |
| 7 | Pass/Fail Threshold | Pass if and only if correctAnswers/total ≥ 0.70 |
| 8 | Quiz List Completeness | List returns all quizzes with correct question counts |
| 10 | Password Length Validation | Passwords < 8 chars rejected, ≥ 8 chars accepted |
| 11 | Dashboard Chronological Ordering | Sessions sorted by completion date descending |
| 12 | Repeat Attempt Preservation | K completions = K records on dashboard |
| 13 | Guest Session Non-Association | Guest sessions have null userId and calculable results |

## Deployment (live demo)

The API runs on **Azure Container Apps** (Consumption plan, scales to zero) with an
**Azure SQL Database** on the free offer (auto-pauses when the monthly free amount is used).
The front end ([quiz-web](https://github.com/cleytonrs/quiz-web)) runs on **Azure Static Web Apps** (Free).

- **CI/CD:** on every push to `main`, GitHub Actions builds and tests the solution, publishes the
  Docker image to GitHub Container Registry and deploys it to Container Apps.
- **No stored cloud credentials:** the pipeline signs in to Azure with OpenID Connect (federated credentials).
- **Infrastructure:** [`deploy/azure-setup.sh`](deploy/azure-setup.sh) creates every resource from Azure Cloud Shell.
- **Production configuration** comes from environment variables / Container Apps secrets:
  `ConnectionStrings__DefaultConnection`, `Jwt__Key`, `Cors__FrontendUrl`,
  `Database__MigrateOnStartup`, `Database__SeedSampleData`, `Swagger__Enabled` and `Admin__Email`.
- `GET /health` is a liveness endpoint that does not touch the database, so health probes
  don't keep the serverless database awake.

> The first request after a period of inactivity can take 30–60 seconds while the container
> and the database resume.

### Run with Docker

```bash
docker build -t quiz-api .
docker run -p 8080:8080 \
  -e ConnectionStrings__DefaultConnection="<connection string>" \
  -e Jwt__Key="<at least 32 random characters>" \
  -e Database__MigrateOnStartup=true \
  quiz-api
```

## License

This project is licensed under the MIT License.