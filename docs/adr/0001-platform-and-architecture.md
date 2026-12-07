# ADR 0001: Platform and architecture

Status: accepted (7 Dec 2026)

- **.NET 10 LTS** (supported to Nov 2028). .NET 8 and 9 reached end of support on 10 Nov 2026.
- **Modular monolith.** Domain rules live in `CivicLink.Domain` with no framework or database dependencies, so they are unit-testable and reusable by the API, admin and field clients' validation contracts.
- **Status vs. flags.** Operational status (`IncidentStatus`) is separate from community verification, moderation (`IsHidden`) and official references. A resident-recorded reference never implies municipal acknowledgement; only a municipal user of the same municipality can acknowledge.
- **Spatial.** Production queries use SQL Server `geography` with a spatial index. `GeoMath` is the reference implementation and test oracle only.
- **Duplicates** are merged, never deleted: every resident report, verification and reference is preserved on the primary incident.
