# Network architecture

Windows WPF clients → HTTPS → central ASP.NET Core service → EF Core / SQL Server (target).
For Development only, SQLite on the server is the default provider. SQL Server can be selected through secure local configuration.

- Domain: academic rules and types, no infrastructure dependencies.
- Contracts: DTOs for client/server communication and role names.
- Application: use case contracts and preview models.
- ExcelEngine: initial Arabic attempt and grade-field mapping.
- Infrastructure: EF Core persistence, Identity users and user administration audit.
- Reporting: approved transcript/report generation boundary.
- Server: authentication, role policy, development database initialization, protected account management.
- Desktop: native WPF with responsive Arabic RTL layout; no direct database access.
- Tests: synthetic unit and API integration tests; never use real university records in public CI.

## Planned import workflow

Select workbook → automatic layout recognition → preview students, metadata, subjects, grades → review only unresolved exceptions → authorized approval → atomic import with audit.

Support .xls, .xlsx and .xlsm without executing macros. Capture sheet/cell provenance, existing cached formula results, missing vs zero and unknown values. Do not fabricate missing cohort, course name, or grade. Use normalized labels only for recognition, retain source data. Deduplicate by validated identity, not just name. Parse repeated page headers without treating them as students.

## Deployment
The current application is a localhost development build. Before networking deployment, implement production migrations, session revocation, key management, authorization across academic features, certificate and DNS configuration, network restrictions, and backup/restore. See database.md for testing. No academic data endpoints are enabled.
