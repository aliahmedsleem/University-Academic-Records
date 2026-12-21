# Infrastructure
Defines EF Core persistence for ASP.NET Core Identity and user administration audit events.
Supported development providers: SQLite (default, server-local only) and SQL Server (explicit connection).
The desktop never accesses either provider directly. The schema is created with EnsureCreated only in Development/Testing. Production migrations, backup/recovery and DB security configuration will be implemented before accepting real academic records.
