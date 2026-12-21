# Network architecture

Windows WPF clients → HTTPS → central ASP.NET Core service → EF Core / SQL Server (planned).

Project dependencies:
- Domain: academic rules and types, no infrastructure dependencies.
- Contracts: DTOs for client/server communication.
- Application: use case contracts and preview models.
- ExcelEngine: workbook adapter and automatic detection; initial Arabic label mapping only.
- Infrastructure: database and authentication implementation boundary.
- Reporting: approved transcript/report generation boundary.
- Server: composition root, API, authorization and audit enforcement (health endpoint only at present).
- Desktop: native WPF presentation and HTTP client. No direct database access.
- Tests: synthetic unit tests; never use real university records in public GitHub CI.

## Planned import workflow

Select workbook → automatic layout recognition → preview students, metadata, subjects, grades → review only unresolved exceptions → authorized approval → atomic import with audit.

Support .xls, .xlsx and .xlsm without executing macros. Capture sheet/cell provenance, existing cached formula results, missing vs zero and unknown values. Do not fabricate missing cohort, course name, or grade. Use normalized labels only for recognition, retain source data. Deduplicate by validated identity, not just name. Parse repeated page headers without treating them as students.

## Deployment and security
Development is localhost HTTPS. LAN deployment requires a trusted server certificate with the correct DNS name, DNS resolution, a firewall rule limited to authorized client networks, and allowed host configuration. Configure SQL Server on a private interface, run a server-side migration, keep connection strings outside Git, and implement authentication, authorization and audit before any real student data is accepted. The current foundation exposes no academic data endpoints.
