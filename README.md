# Verus Coding Exercise — Company API and Frontend

A .NET 10 Web API and an Angular 22 frontend for submitting, validating and
searching company records.

- **Backend** — hexagonal (ports and adapters) architecture, repository +
  unit of work over EF Core, NUnit test suite.
- **Frontend** — the same ports-and-adapters split applied to Angular, with a
  JWT handshake against the API.

---

## Prerequisites

| Tool | Version | Check with |
|---|---|---|
| .NET SDK | 10.0 or later | `dotnet --version` |
| Node.js | 20 or later | `node --version` |
| npm | 10 or later | `npm --version` |

No database, no Docker, no other services. The API runs against an in-memory
store and seeds itself on startup.

---

## Running the backend

From the repository root:

```bash
cd backend

# 1. Restore and build. Restore is implicit in `run`, but doing it explicitly
#    makes a package problem obvious before the app tries to start.
dotnet restore
dotnet build

# 2. Run the API.
dotnet run --project src/Verus.Companies.Api
```

The API is then available at:

| What | Where |
|---|---|
| HTTP | http://localhost:5000 |
| HTTPS | https://localhost:7000 |
| Swagger UI | http://localhost:5000/swagger |
| Health check | http://localhost:5000/health |

Browsing to `http://localhost:5000` redirects to Swagger.

**Confirm it started:**

```bash
curl http://localhost:5000/health          # -> Healthy
```

### If HTTPS fails to start

The default profile binds both ports and needs a trusted development
certificate. If you see a certificate error, either trust one:

```bash
dotnet dev-certs https --trust
```

…or skip HTTPS entirely — the frontend talks to the HTTP port anyway:

```bash
dotnet run --project src/Verus.Companies.Api --launch-profile http-only
```

### If port 5000 is already in use

```bash
dotnet run --project src/Verus.Companies.Api --urls "http://localhost:5050"
```

Change `apiBaseUrl` in `frontend/src/environments/environment.ts` to match, or
the frontend will keep calling port 5000.

### Configuration worth knowing

All in `backend/src/Verus.Companies.Api/appsettings.json`:

| Setting | Default | Purpose |
|---|---|---|
| `Persistence:Provider` | `InMemory` | `Sqlite` or `SqlServer` switch to a real database |
| `Persistence:SeedSampleData` | `true` | Seeds five example companies on startup |
| `Relevance:Threshold` | `0.55` | Minimum score for a submission to be accepted |
| `Relevance:AllowLocalHosts` | `false` | `true` in Development, so `localhost` URLs bypass the relevance gate |
| `Swagger:Enabled` | `true` | Set `false` to hide the endpoint explorer |
| `Jwt:SigningKey` | placeholder | Must be 32+ characters; startup fails fast otherwise |
| `DemoUsers:Users` | admin, analyst | Seed accounts, PBKDF2-hashed on load |

---

## Running the frontend

In a second terminal, with the backend already running:

```bash
cd frontend
npm install
npm start
```

Open **http://localhost:4200** and sign in.

| Username | Password |
|---|---|
| `admin` | `Passw0rd!` |
| `analyst` | `Passw0rd!` |

(That is a zero in `Passw0rd!`.)

If the UI loads but every request fails, the backend is not running or is on a
different port — the app says so explicitly rather than showing a generic error.

Other frontend commands:

```bash
npm run build      # production build into dist/
npm run watch      # development build, watch mode
npm test           # Jasmine/Karma
```

---

## Running the tests

```bash
cd backend
dotnet test                                          # everything
dotnet test tests/Verus.Companies.UnitTests          # unit tests only
dotnet test tests/Verus.Companies.IntegrationTests   # HTTP pipeline tests only
dotnet test --filter "FullyQualifiedName~CompanyServiceTests"   # one fixture
```

```bash
cd frontend
npm test
```

The integration tests boot the real application through
`WebApplicationFactory`, so they need no running server and no free port.

Optionally, to reproduce the relevance-weight tuning:

```bash
cd backend/tests
python3 verify_relevance.py    # 40 labelled pairs, expects 0 failures
```

### Trying the API without the UI

Every company endpoint needs a bearer token. Easiest route is Swagger: call
`POST /api/auth/login`, copy the `accessToken`, click **Authorize**, paste it.

With curl:

```bash
TOKEN=$(curl -s -X POST http://localhost:5000/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"username":"admin","password":"Passw0rd!"}' | jq -r .accessToken)

curl -X POST http://localhost:5000/api/companies \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"name":"Contoso","websiteUrl":"https://www.contoso.com"}'

# Rejected: the name is not relevant to the domain
curl -X POST http://localhost:5000/api/companies \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"name":"Contoso","websiteUrl":"https://www.google.com"}'
```

---

## API

| Method | Route | Purpose | Success | Failure |
|---|---|---|---|---|
| `POST` | `/api/auth/login` | Exchange credentials for a JWT | `200` | `400`, `401` |
| `GET` | `/api/auth/me` | Current user from the token | `200` | `401` |
| `POST` | `/api/companies` | Submit a company | `201` + `Location` | `400`, `409` |
| `GET` | `/api/companies` | All companies | `200` | — |
| `GET` | `/api/companies/search` | Filtered, sorted, paged search | `200` | `400` |
| `GET` | `/api/companies/{id}` | One company | `200` | `404` |
| `PUT` | `/api/companies/{id}` | Replace a company | `200` | `400`, `404`, `409` |
| `DELETE` | `/api/companies/{id}` | Delete a company | `204` | `404` |

**Search parameters:** `name`, `domain`, `q`, `minRelevance`, `sortBy`
(`relevance` \| `name` \| `createdAt`), `sortDirection` (`asc` \| `desc`),
`page`, `pageSize`.

Errors are RFC 7807 `ProblemDetails`. Validation failures use
`ValidationProblemDetails`, so the client can map messages back to the
individual fields that caused them:

```json
{
  "title": "Validation failed",
  "status": 400,
  "errors": {
    "name": ["Company name must not be empty."],
    "websiteUrl": ["Website URL must be a valid, well-formed absolute URL."]
  }
}
```

---

## Architecture

The dependency rule is one-directional: **Domain ← Application ← Infrastructure/API**.
Domain has zero package references, by design — if one ever appears in
`Verus.Companies.Domain.csproj`, the rule has been broken.

```
                     ┌──────────────────────────────┐
   HTTP ──driving──► │  API (controllers, JWT, MW)  │
                     └──────────────┬───────────────┘
                                    │
                     ┌──────────────▼───────────────┐
                     │  Application                 │
                     │  use cases + PORTS           │
                     │  ICompanyRepository          │
                     │  IUnitOfWork                 │
                     │  IRelevanceStrategy          │
                     └──────────────┬───────────────┘
                                    │
                     ┌──────────────▼───────────────┐
                     │  Domain                      │
                     │  Company, CompanyName,       │
                     │  WebsiteUrl — no deps        │
                     └──────────────────────────────┘
                                    ▲
                     ┌──────────────┴───────────────┐
                     │  Infrastructure — ADAPTERS   │ ◄──driven── EF Core, JWT
                     │  EF repository, UnitOfWork,  │
                     │  JwtAccessTokenIssuer        │
                     └──────────────────────────────┘
```

| Layer | Project | Contains |
|---|---|---|
| Domain | `Verus.Companies.Domain` | `Company` aggregate, `CompanyName` / `WebsiteUrl` value objects, `IClock` |
| Application | `Verus.Companies.Application` | Use cases, DTOs, ports, relevance strategy, `Result<T>` |
| Infrastructure | `Verus.Companies.Infrastructure` | EF Core context + migrations, repository, unit of work, JWT issuer, password hashing |
| API | `Verus.Companies.Api` | Controllers, auth wiring, ProblemDetails middleware, Swagger |

**Where the business logic lives.** Controllers do three things: call a service,
map a failure to a problem response, map a success to a 2xx. No branching on
business rules. The rules live in `CompanyService` and in the value objects.

**Why value objects.** `CompanyName.Create` and `WebsiteUrl.Create` are the only
ways to construct those types, so holding an instance is proof that validation
already ran. There is no path through the code that produces an unvalidated
company.

---

## Persistence — and a note on the brief

The brief says *"store validated company records in memory only, do not use a
database"*, and *"design the persistence layer so that a database can be
introduced later with minimal changes"*.

The default configuration honours the first requirement: the EF Core **in-memory
provider**, no database. The second requirement is demonstrated rather than
merely asserted — SQLite and SQL Server providers and a real migration are
included, and switching to one is a configuration change:

```jsonc
// appsettings.json — the default
"Persistence": { "Provider": "InMemory" }

// switch to a real database; no code changes
"Persistence": {
  "Provider": "Sqlite",
  "ConnectionString": "Data Source=companies.db"
}
```

Nothing above `Infrastructure` moves when this changes, because everything above
depends on `ICompanyRepository` and `IUnitOfWork` rather than on EF.

Migrations are in `Infrastructure/Persistence/Migrations` and are applied at
startup for relational providers:

```bash
dotnet ef migrations add <Name> \
  -p src/Verus.Companies.Infrastructure -s src/Verus.Companies.Api
```

**Internal structures stay internal.** The repository returns materialised
`IReadOnlyList<T>`; no `IQueryable` escapes it. Callers cannot reach through the
abstraction into the store, and a deferred query cannot blow up in a controller.

**Repository vs. unit of work.** The repository records intent; nothing is
durable until `IUnitOfWork.SaveChangesAsync`. Keeping commit out of the
repository is what allows one use case to touch several aggregates and still
commit atomically. On the in-memory provider `BeginTransactionAsync` returns a
no-op scope deliberately — callers must not assume rollback protection the
configured store does not offer.

---

## The relevance strategy

The brief asks for a *"modern, reasonable and explainable"* way to decide
whether a company name is relevant to its website URL.

`DomainSimilarityRelevanceStrategy` compares the normalised name against the
registrable domain label using four independent signals:

| Signal | Weight | Catches |
|---|---|---|
| `direct-match` | 0.45 | `Acme Widgets` → acmewidgets.com |
| `token-coverage` | 0.30 | `Northwind Traders` → northwind.com |
| `fuzzy-similarity` | 0.15 | typos, plurals, abbreviations |
| `acronym` | 0.20 | `International Business Machines` → ibm.com |

Names are normalised first: lowercased, punctuation stripped, and legal suffixes
(`Inc`, `LLC`, `Ltd`, `GmbH`…) removed, so `Acme Widgets, Inc.` and
`acmewidgets.com` compare as equal.

**Why the scores are combined the way they are.** The final score is
`0.4 × weighted mean + 0.6 × strongest signal`. Evidence of relevance is
*disjunctive*: an exact acronym match settles the question on its own even when
the other three signals stay quiet. A pure weighted mean would bury it — IBM
scored 0.49 against a 0.55 threshold and was wrongly rejected. Leaning on the
strongest signal is safe because an unrelated pair has no strong signal to be
lifted by.

**It is offline and deterministic.** No network call, so it cannot fail because
a third party is down, and the same input always produces the same score — which
is what makes the stored value reproducible and the decision auditable.

**It is explainable.** Every signal returns its score and a human-readable
reason, and those travel with the response. A rejection tells the user *why*:

```
Company name 'Contoso' does not appear to be relevant to 'google.com'
(relevance 0.24 (threshold 0.55); strongest signals: fuzzy-similarity 0.36,
direct-match 0.00, token-coverage 0.00).
```

Weights and threshold are configurable under `Relevance` in `appsettings.json`.
They were chosen by sweeping the parameters against a labelled set of 40 matched
and mismatched pairs; `backend/tests/verify_relevance.py` reproduces that sweep
and shows the current settings separating all 40 cases with a margin of 0.13.

Swapping the whole approach — for page-content inspection, or an ML scorer —
means providing a different `IRelevanceStrategy` and changing one registration.
Nothing that consumes it changes.

---

## Frontend

Angular 22 with Angular Material, styled as a dark dashboard in the
[Black Dashboard](https://demos.creative-tim.com/black-dashboard-angular/) idiom:
fixed sidebar, `#1e1e2f` canvas, `#27293d` cards, gradient accents.

Two screens behind the shell:

- **Dashboard** — headline figures (total companies, average relevance, strong
  matches, weakest match) and a Chart.js relevance-distribution chart.
- **Companies** — the submission form and the searchable results table.

Every figure on the dashboard is derived from data the API actually returns.
There are no invented metrics, and the stats are `computed()` from the same
signal that feeds the companies table, so the two screens cannot disagree.

**How the theming works.** Material's prebuilt `magenta-violet` theme supplies
the full set of `--mat-sys-*` design tokens; `styles.css` repoints those tokens
at the Black Dashboard palette. Every Material component reads those variables,
so restyling the design system happens in one block rather than component by
component — and no SCSS compilation step is introduced.

The same hexagonal split as before:

```
src/app/
  domain/          models + PORTS (interfaces + InjectionTokens)
  application/     use cases and signal-based state
  infrastructure/  ADAPTERS: HTTP, localStorage, JWT interceptor, route guards
  ui/              standalone components — render signals, call services
```

Worth noting what the UI rework touched: only `ui/` and one computed property in
`application/`. The domain models, the ports, and every HTTP/storage adapter were
untouched — which is the practical payoff of the layering, and is easy to verify
in the diff.

Ports are declared as an interface plus an `InjectionToken`, not an
`@Injectable` class. That is what makes the dependency point inward: components
and services depend on `COMPANY_REPOSITORY`, and `app.config.ts` binds it to
`CompanyHttpRepository` once. Pointing it at an in-memory fake is a one-line
provider change that no consumer notices.

**JWT handshake.** `POST /api/auth/login` returns a token; `jwtInterceptor`
attaches it to API calls, and only to API calls — blanket-attaching would leak
the credential to any third-party host the app ever calls. A `401` clears the
session and redirects to login, so the UI never sits in a state that looks
signed in but cannot load anything. `authGuard` blocks protected routes, which
is convenience only: the API enforces authorization regardless.

**Error handling.** Components never see an `HttpErrorResponse`.
`problem-details.ts` is the single place where HTTP failures become domain
`AppError`s, including per-field messages the form binds to directly. Status `0`
gets its own message — it almost always means the API is not running or CORS
blocked the call, and "unknown error" would send you hunting in the wrong place.

**Empty results are not errors.** The list distinguishes loading, error, empty
and populated as four explicit states, in that order, so the UI does not flash
"no companies found" while the first request is still in flight.

---

## Testing

| Suite | Location | Covers |
|---|---|---|
| Unit | `backend/tests/Verus.Companies.UnitTests` | Value-object validation, relevance strategy (40 labelled pairs), string metrics against published reference values, `CompanyService` with every collaborator substituted, EF repository against the real provider, password hashing |
| Integration | `backend/tests/Verus.Companies.IntegrationTests` | Full HTTP pipeline via `WebApplicationFactory` — status codes, `Location` header, ProblemDetails bodies, auth enforcement |
| Frontend | `frontend/src/**/*.spec.ts` | Session rehydration and expiry, company state transitions, ProblemDetails translation |

Integration tests drive the real host — real middleware order, real DI graph,
real authentication policy. A re-assembled approximation would not catch a
filter registered in the wrong order or a policy that never gets applied.

`frontend/verify-imports.mjs` is a small static check that every internal import
resolves and every named binding is actually exported; useful before a build.

---

## Notes for review

Things worth knowing, including the parts that are deliberate compromises.

- **Demo users are in configuration.** `DemoUserRepository` implements
  `IUserRepository`, so replacing it with an EF-backed or OIDC-backed store is a
  registration change. Passwords are still PBKDF2-hashed with a per-password
  salt and compared in fixed time — a demo store that verifies with `==` teaches
  the wrong pattern to whoever copies it next.
- **The signing key in `appsettings.json` is a placeholder.** A real deployment
  supplies it from a secret store or environment variable. Startup fails fast if
  it is missing or shorter than 32 characters.
- **Tokens live in `localStorage`,** which is readable by any script on the
  origin. Fine for an exercise; a production system holding sensitive data would
  prefer an httpOnly refresh cookie with an in-memory access token.
- **No refresh tokens.** The client re-authenticates when the token expires.
- **Uniqueness is enforced twice** — in `CompanyService` for a clean `409`, and
  by a unique index on `RegistrableDomain` so two concurrent submissions cannot
  both win the race. The in-memory provider does not enforce indexes, so that
  second guarantee only applies on a relational store.
- **Search re-ranking happens in the application layer.** The store filters,
  sorts and pages; ranking a result against the caller's search term is a
  comparison SQL cannot express, so it is applied to the returned page.
- **`WebsiteUrl` requires a scheme** rather than silently prepending `https://`.
  Quietly repairing input hides genuine mistakes such as `htp://example.com`.
  Non-HTTP schemes are rejected — a `javascript:` URL rendered as an anchor in
  the frontend would be an XSS vector.
- **The public suffix list is a small hardcoded set** covering common multi-part
  suffixes (`co.uk`, `com.au`, …), not the full Public Suffix List. Making it
  exhaustive means injecting a resolver; the domain stays dependency-free today.
```
