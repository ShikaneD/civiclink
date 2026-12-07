# CivicLink Gauteng

Community service-delivery tracking platform (Tshwane first). **Early stage: only the domain core exists.**
See `PROGRESS.md` for the exact state.

## Prerequisites
.NET 10 SDK, Docker (for SQL Server, later), Node 22+ (for web and mobile, later).

## Run the domain tests
```
dotnet test
```

## Database (development)
```
cp .env.example .env   # set a strong password
docker compose up -d sql
```

## Key rules implemented in the domain
- Residents can record official reference numbers; this never marks an incident as officially acknowledged.
- Only a municipal official or department admin of the incident's municipality can acknowledge or assign.
- Only the assigned field worker (or municipal staff) can start work or report resolution, with evidence.
- Resolution is "confirmed" only after two independent residents confirm.
- Community verification needs three distinct non-author residents and does not change operational status.
- Duplicates are merged with every resident report preserved.
