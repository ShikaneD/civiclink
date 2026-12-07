# CivicLink Gauteng – Progress

Last updated: 7 Dec 2026

## Honest state
The environment used so far has **no .NET SDK, no SQL Server, no Docker and no package-registry access**.
The domain core has since been built and tested locally (20/20 passing). Everything else is not yet built. The code was written carefully but
built and verified locally on 7 Dec 2026: 20 of 20 domain tests pass (.NET SDK 10.0.403). Package versions in the test project are unverified and may need bumping.

## Done (written, NOT yet compiled or run)
- Repo skeleton: `CivicLink.slnx`, `global.json` (.NET 10), `.gitignore`, `.env.example`, `docker-compose.yml` (SQL Server only).
- `CivicLink.Domain`: roles, categories, incident aggregate with lifecycle rules, official references,
  verification, independent resolution confirmation, moderation, merge-with-preservation, rule-based duplicate detection.
- `CivicLink.Domain.Tests`: 20 xUnit tests covering the rules above.
- ADR 0001.

## Next (in order)
1. Run `dotnet test`; fix any compile or test failures. Turn on TreatWarningsAsErrors.
2. `CivicLink.Infrastructure`: EF Core + SQL Server entities, `geography` column with spatial index, migrations.
3. `CivicLink.Api`: ASP.NET Core Identity, JWT + rotating refresh tokens, tenant/ownership authorisation, incident endpoints, blob storage abstraction.
4. Integration tests against SQL Server in containers (Testcontainers).
5. Admin web (React, Vite, Tailwind), then resident mobile (Expo), then field app.
6. Notifications (FCM boundary), offline sync, announcements, campaigns, i18n, analytics.
7. CI pipeline, Dockerfile for API, deployment docs, POPIA checklist.

## Not started
Everything in 2–7 above. No API, database migration, mobile app, admin dashboard or field app exists yet.

## Blocked / external dependencies
- Build and test need a machine with .NET 10 SDK, Node 22+, Docker.
- FCM, map provider and Azure Blob are external; boundaries will be interfaces until you supply accounts (no costs incurred without your approval).
