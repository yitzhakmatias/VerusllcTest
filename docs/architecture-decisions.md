# Architecture decision record

Short records of the decisions worth defending in review, each with the
alternative that was rejected and why.

---

## ADR-001 — Hexagonal (ports and adapters) over a layered N-tier

**Context.** The brief asks for clear separation of concerns, minimal coupling
between layers, and business logic outside controllers.

**Decision.** Ports-and-adapters. The Application layer declares the interfaces
it needs (`ICompanyRepository`, `IUnitOfWork`, `IRelevanceStrategy`) and
Infrastructure supplies implementations.

**Why not classic N-tier.** In a conventional Controller → Service → Repository
→ EF stack, the service layer references the data layer, so the dependency
points *outward* toward the infrastructure. Every business-rule test then needs
a database or a mock of a concrete class. Here the arrow is inverted: the
Application layer owns the contract, and Infrastructure implements it.

**Consequence.** `CompanyServiceTests` runs the complete rule set with no
database and no HTTP host. The extra cost is one interface per collaborator,
which is a fair price for that.

**Enforcement.** `Verus.Companies.Domain.csproj` has zero `PackageReference` and
zero `ProjectReference` entries. If a package ever appears there, the dependency
rule has been broken and it is visible in a one-line diff.

---

## ADR-002 — Repository and unit of work over EF Core, despite EF already being both

**Context.** `DbContext` is a unit of work and `DbSet<T>` is a repository, so
wrapping them is sometimes redundant ceremony.

**Decision.** Wrap them anyway, but keep the wrapper thin and honest.

**Why.** The brief explicitly requires that a database can be introduced later
with minimal changes and that internal storage structures are not exposed
outside the application layer. Depending on `DbContext` directly would put an EF
type in the signature of every use case and make the "swap the store" claim
untestable.

**The rule that gives it value.** No `IQueryable` leaves the repository. Callers
receive materialised `IReadOnlyList<T>`. A repository that returns `IQueryable`
is a leaky abstraction — the caller can compose arbitrary queries, the storage
technology dictates what works, and a deferred query fails only when someone
enumerates it in a controller.

**Consequence.** New query shapes require a new method on the port rather than
ad-hoc LINQ at the call site. That is a real cost, accepted because it keeps the
set of queries the system can issue finite and reviewable. `CompanySearchCriteria`
absorbs new *filters* without changing the port's signature.

---

## ADR-003 — In-memory by default, with real migrations available

**Context.** The brief says in-memory only, no database — and also says the
design must let a database be introduced with minimal changes. The user also
asked for EF Core migrations.

**Decision.** Default to the EF Core in-memory provider. Ship SQLite and SQL
Server providers plus a real migration, selectable by configuration.

**Why this resolves the tension.** The default configuration obeys the brief
literally. The alternative providers turn "a database could be introduced later"
from an assertion into something a reviewer can verify by editing one setting.

**Rejected: a hand-rolled `ConcurrentDictionary` repository.** It satisfies the
brief but proves nothing about swappability, and it would not exercise the value
converters or the query translation that a real store requires.

**Consequence.** `UnitOfWork.BeginTransactionAsync` returns a no-op scope on the
in-memory provider, logged explicitly. The unique index on `RegistrableDomain`
is likewise not enforced there. Both are documented rather than hidden, because
a caller assuming rollback protection they do not have is worse than a caller
who knows the limitation.

---

## ADR-004 — Offline, multi-signal relevance scoring

**Context.** The brief asks for a "modern, reasonable, explainable" relevance
strategy and leaves the technique open.

**Decision.** Four weighted, independent signals over the normalised name and
the registrable domain label — direct match, token coverage, fuzzy similarity,
acronym — combined and compared against a configurable threshold.

**Why not fetch the page and inspect its content.** It would be more accurate on
paper and much worse in practice: submissions become slow, the endpoint fails
when a third-party site is down, results stop being reproducible, and every unit
test needs a network stub. The port (`IRelevanceStrategy`) is designed so that
this can be added later as an alternative implementation.

**Why not a single metric.** Jaro-Winkler alone rewards a shared prefix but is
blind to word order; Dice alone is order-insensitive but ignores prefixes;
neither catches acronyms. Each signal covers a failure mode of the others.

**Why the final score leans on the strongest signal (0.6) over the mean (0.4).**
Evidence of relevance is disjunctive. An exact acronym match settles the question
even when the other signals are silent — a pure weighted mean scored
`International Business Machines` → ibm.com at 0.49 against a 0.55 threshold and
wrongly rejected it. Leaning on the strongest signal is safe because an unrelated
pair has no strong signal to be lifted by; the rejected pairs in the labelled set
top out around 0.41.

**How the numbers were chosen.** A parameter sweep over acronym weight, blend
factor and threshold against 40 labelled pairs. The chosen settings separate all
40 with a minimum margin of 0.13. `backend/tests/verify_relevance.py` reproduces
it.

**Consequence.** The strategy is a heuristic and will misjudge edge cases — a
rebrand where the domain has not caught up, or a holding company whose name
shares nothing with its site. The threshold is configurable for exactly that
reason, and every rejection explains itself so a user can tell whether they hit
a genuine mismatch or a limitation of the scorer.

---

## ADR-005 — `Result<T>` for expected failures, exceptions for genuine faults

**Context.** Validation failure and "not found" are ordinary outcomes, not
exceptional conditions.

**Decision.** Use cases return `Result<T>` carrying typed `Error`s. Exceptions
are reserved for programming errors and infrastructure faults, and the
ProblemDetails middleware is the backstop.

**Why.** A failure that is part of the contract belongs in the signature, where
the compiler and the reader can both see it. Exceptions for control flow hide
that, and cost a stack unwind on a completely routine path.

**Consequence.** Callers must check `IsFailure`. `ResultExtensions.ToProblem` is
the single translation point from `ErrorType` to HTTP status, so the mapping is
applied identically on every endpoint instead of being re-decided per action.

---

## ADR-006 — Self-validating value objects instead of annotations alone

**Context.** Name and URL rules could live in data annotations on the DTO.

**Decision.** Rules live in `CompanyName` and `WebsiteUrl`; annotations on the
DTOs are a cheap first pass at the edge.

**Why.** Annotations only run when something goes through model binding. A
seeder, a background job or a future message consumer would bypass them
entirely. Because the constructors are private and `Create` is the only entry
point, holding a `CompanyName` *is* proof it was validated.

**Consequence.** EF needs value converters to persist them, and an explicit
`ValueComparer` — without one, EF falls back to reference equality for converted
reference types and would not detect a changed value object. Reconstruction on
read deliberately does not re-validate: tightening a rule later must not make
existing rows unreadable.

---

## ADR-007 — Denormalised `NormalizedName` and `RegistrableDomain` columns

**Context.** Search filters on the normalised name and the registrable domain,
both derived from value objects.

**Decision.** Persist them as real, indexed columns maintained by the aggregate.

**Why.** Filtering on a computed property forces client-side evaluation — every
row loaded into memory before the predicate runs. Persisting the projection
keeps the predicate translatable to SQL and indexable.

**Consequence.** Two columns must be kept in step with the value objects. That
is contained inside `Company.Create` and `Company.Update`, so no caller can
forget.

---

## ADR-008 — Ports as `InjectionToken`s on the frontend

**Context.** Angular services are usually injected by concrete class.

**Decision.** Frontend ports are an interface plus an `InjectionToken`; adapters
are bound in `app.config.ts`.

**Why.** Injecting by class makes the dependency point outward at the HTTP
implementation — the same mistake as N-tier, one language over. With a token,
components and application services depend only on the contract.

**Consequence.** Slightly more ceremony per port. In exchange, swapping
`COMPANY_REPOSITORY` for an in-memory fake — demo mode, offline mode, tests — is
one line, and `company.service.spec.ts` uses a hand-written stub with no HTTP
mocking framework at all.

---

## ADR-009 — Symmetric JWT, no refresh tokens

**Context.** The brief does not mention authentication; it was requested on top.

**Decision.** HMAC-SHA256 access tokens, 60-minute lifetime, no refresh flow.

**Why symmetric.** One service issues and validates the tokens. Asymmetric keys
buy the ability for other services to validate without the signing secret, which
is value this system cannot use yet.

**Why no refresh tokens.** Rotation, reuse detection and revocation are a
meaningful amount of machinery. With a 60-minute token and a client that
redirects cleanly on `401`, the cost outweighs the benefit at this size.

**Consequence.** Users re-authenticate hourly. Issuer, audience, lifetime and
signing key are all validated — leaving issuer or audience validation off would
accept a correctly signed token minted for a different application.

**Enforcement note.** `authGuard` is convenience only. Every company endpoint
carries `[Authorize]`, so authorization does not depend on the client behaving.
