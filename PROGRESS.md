# CivicLink Gauteng – Progress

Last updated: 7 Dec 2026

## Verified (built and tested locally: .NET SDK 10.0.403, SQL Server LocalDB)
Test run: 25 of 25 passing.

### Domain core (`src/CivicLink.Domain`) – 20 tests
- Incident aggregate with lifecycle rules, official references, community verification,
  independent resolution confirmation, moderation, merge with report preservation,
  rule-based duplicate detection.

### Persistence (`src/CivicLink.Infrastructure`) – 5 integration tests
- EF Core 10 mapping of the Incident aggregate to SQL Server.
- `geography` column derived from latitude/longitude, with a spatial index (hand-written migration).
- Migrations: `InitialCreate`, `AddIncidentSpatialIndex`.
- Repository with a SQL-side spatial duplicate search, then domain rules.
- Optimistic concurrency via row version.
- Development database: LocalDB (`CivicLink_Dev`); tests use throwaway LocalDB databases.

## Known limitations
- Verifier and confirmer sets are stored as JSON on the incident row (not queryable per user).
- Adding reports or references without changing the incident row does not bump the row version.
- No Municipality, Ward or Department tables yet (IDs only, no foreign keys).
- EF package versions are floating (`10.0.*`); pin before release.

## Not started
- ASP.NET Core API, authentication and authorisation (Identity, JWT, refresh tokens).
- File/photo storage, notifications, offline sync.
- Admin dashboard, resident mobile app, field app.
- CI pipeline, API Dockerfile, deployment docs, POPIA checklist.

## Next milestone (M2): API foundation
Identity and JWT with rotating refresh tokens, group/organisation and role model,
incident endpoints with server-side authorisation, API integration tests.