# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Repository overview

A coding-exercise project (see `Coding Exercise Angular .Net.pdf`) implementing a "Companies" CRUD + search app:

- `backend/` — ASP.NET Core (.NET 10) Web API, Clean Architecture (Domain → Application → Infrastructure → Api).
- `frontend/` — Angular 22 standalone app, hexagonal/ports-and-adapters layering that mirrors the backend.

## Common commands

### Backend (run from `backend/`)

```
dotnet build                                            # build the whole solution
dotnet test                                              # run unit + integration tests
dotnet test tests/Verus.Companies.UnitTests              # unit tests only
dotnet test --filter "FullyQualifiedName~CompanyServiceTests"   # single fixture/test
dotnet run --project src/Verus.Companies.Api             # run the API (binds :7000 https / :5000 http)
dotnet run --project src/Verus.Companies.Api --launch-profile http-only   # no dev cert needed
```

The API serves Swagger UI at the root (`/swagger`) by default (`Swagger:Enabled` in `appsettings.json`), and `/health` for a health check. Persistence defaults to EF Core's InMemory provider with sample data seeded on startup (`Persistence` section in `appsettings.json`) — no external DB is required to run or test.

Tests use NUnit + NSubstitute. Integration tests boot the real pipeline via `WebApplicationFactory<Program>` (see `Program.cs`'s `public partial class Program` and the `InternalsVisibleTo` in the Api csproj) rather than a re-assembled approximation of it.

`backend/tests/verify_relevance.py` is a standalone Python reference port of `DomainSimilarityRelevanceStrategy` used to validate the NUnit relevance test matrix / tune weights independent of the .NET build (`python3 verify_relevance.py`). Not part of the build — update it alongside the C# strategy if the scoring weights change, since it's what makes the tuning reproducible.

`TreatWarningsAsErrors` is enabled on the Api project — a build with warnings fails.

### Frontend (run from `frontend/`)

```
npm install
npm start          # ng serve, http://localhost:4200
npm run build      # production build
npm run watch      # dev build, watch mode
npm test           # ng test (Karma/Jasmine)
```

The dev environment (`src/environments/environment.ts`) points at an absolute API base URL (`http://localhost:5000`) rather than a dev-server proxy, so CORS is actually exercised in development instead of only failing after deploy. Demo login credentials are seeded server-side in `appsettings.json` under `DemoUsers` (e.g. `admin` / `Passw0rd!`).

## Architecture

### Backend: Clean Architecture, strict dependency direction

Four projects, each depending only on the layer(s) inward of it (see the composition-root comment at the top of `Program.cs` for the canonical statement of this):

- **`Verus.Companies.Domain`** — entities (`Company`), value objects (`CompanyName`, `WebsiteUrl`), domain exceptions. Depends on nothing else in the solution.
- **`Verus.Companies.Application`** — use cases (`CompanyService`, `AuthenticationService`), all collaborator interfaces ("ports": `ICompanyRepository`, `IUnitOfWork`, `IRelevanceStrategy`, `IAuthenticationPorts`), DTOs, validation, and the relevance-scoring strategy. Depends only on Domain. This is where business rules live — by design, controllers must not contain business logic.
- **`Verus.Companies.Infrastructure`** — EF Core persistence (`CompaniesDbContext`, repositories, migrations), JWT issuing, password hashing, the demo user store. Implements the Application-layer ports. Depends on Application + Domain.
- **`Verus.Companies.Api`** — controllers, middleware, DI wiring, HTTP contracts. Controllers are thin adapters: translate HTTP ↔ service call ↔ `Result` ↔ ProblemDetails, nothing else. Depends on Application + Infrastructure.

Each layer exposes its own `*ServiceCollectionExtensions` for DI registration, composed top-to-bottom in `Program.cs`.

Cross-cutting patterns:
- **`Result`/`Result<T>`** (`Application/Common/Result.cs`) is the return type for every use-case method instead of thrown exceptions for expected failures (validation, not-found, conflict). `ResultExtensions.ToProblem()` in the Api project maps a failed `Result` onto the appropriate ProblemDetails response.
- Business rules are validated in a fixed order inside `CompanyService`: (1) shape/format via domain value objects, (2) name-to-website relevance, (3) uniqueness by registrable domain. Each stage short-circuits on failure.

### Relevance scoring (`DomainSimilarityRelevanceStrategy`)

Decides whether a submitted company name is plausibly related to its website, fully offline/deterministic — no network calls. Combines four weighted signals (direct match, token coverage, fuzzy similarity via Jaro-Winkler/Dice, acronym match) into a blended score against a configurable threshold (`Relevance` section in `appsettings.json`). Every signal is returned alongside the score so a rejection is explainable rather than opaque. When touching the weights/threshold, keep `backend/tests/verify_relevance.py` in sync and re-run it to validate the accept/reject test matrix before trusting `dotnet test`.

### Frontend: hexagonal layering, mirrors the backend

TypeScript path aliases (`tsconfig.json`) enforce the same inward-facing dependency direction as the backend:

- **`@domain/*`** — models (`Company`, `AppError`, auth models) and ports (interfaces: `AuthPort`, `CompanyRepositoryPort`). No Angular/HTTP dependencies.
- **`@application/*`** — services/state that orchestrate ports to implement use cases.
- **`@infrastructure/*`** — concrete adapters: HTTP gateways/repositories implementing the domain ports, the JWT interceptor, route guards, local-storage session storage.
- **`@ui/*`** — standalone components (`login`, `companies-page`, `company-form`, `company-list`, layout shell).

Routes (`app.routes.ts`) lazy-load every feature component so an unauthenticated visitor's bundle is limited to the login screen; `authGuard` / `anonymousOnlyGuard` (`@infrastructure/guards/auth.guard`) gate `companies` vs `login`. The JWT interceptor attaches the bearer token from local-session storage to outgoing API calls.

Components default to `OnPush` change detection (set globally in `angular.json` schematics).
