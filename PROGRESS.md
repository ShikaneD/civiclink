# CivicLink Gauteng – Progress

Last updated: 7 Dec 2026

## Verified (built and tested locally: .NET SDK 10.0.403, SQL Server LocalDB)
Test run: 35 of 35 passing (20 domain, 5 persistence, 10 API).

### Domain core (`src/CivicLink.Domain`) – 20 tests
- Incident aggregate with lifecycle rules, official references, community verification,
  independent resolution confirmation, moderation, merge with report preservation,
  rule-based duplicate detection.

### Persistence (`src/CivicLink.Infrastructure`) – 5 integration tests
- EF Core 10 mapping to SQL Server; `geography` column with spatial index (hand-written migration).
- Migrations: `InitialCreate`, `AddIncidentSpatialIndex`, `AddIdentity`.
- Repository with SQL-side spatial duplicate search, then domain rules.
- Optimistic concurrency via row version.

### Authentication API (`src/CivicLink.Api`) – 10 integration tests
- ASP.NET Core Identity (user store in SQL Server), password minimum 10 characters, lockout after 5 failures.
- JWT access tokens (15 min) and rotating refresh tokens (hashed at rest, family revocation on reuse).
- Endpoints: `POST /api/auth/register|login|refresh|logout`, `GET /api/me`, `GET /health`.
- Self-registration always creates a Resident (role cannot be chosen by the client).
- Per-IP rate limiting on auth endpoints.
- Tests run the real API pipeline against throwaway LocalDB databases.

## Known limitations
- The API has not yet been run manually outside the automated tests.
- No email verification or password reset yet.
- Verifier and confirmer sets are stored as JSON on the incident row (not queryable per user).
- No Municipality, Ward or Department tables yet (IDs only, no foreign keys).
- Elevated roles (official, field worker, moderator) can only be assigned directly in the database for now; no admin endpoint exists.
- EF and ASP.NET package versions are floating (`10.0.*`); pin before release.

## Not started
- Incident endpoints (create, nearby duplicates, verify, official reference, moderation).
- Role administration, organisations/groups, municipality and ward reference data.
- File/photo storage, notifications, offline sync.
- Admin dashboard, resident mobile app, field app.
- CI pipeline, API Dockerfile, deployment docs, POPIA checklist.

## Next milestone (M2b): incident API
Server-side authorised endpoints for the incident lifecycle, built on the domain rules, with API tests.