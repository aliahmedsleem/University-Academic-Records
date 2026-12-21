# Database and authentication milestone

Default Development provider: SQLite in the server's App_Data/uarms-dev.db, created automatically. It is a local development substitute, not the final institutional database.

To use an existing SQL Server instance for a **fresh disposable development database**, stop the server and configure both settings in the PowerShell session:
```powershell
$env:Database__Provider = "SqlServer"
$env:ConnectionStrings__Uarms = "Server=localhost\SQLEXPRESS;Database=UarmsDev;Integrated Security=True;Encrypt=True;TrustServerCertificate=False"
dotnet run --project src/UARMS.Server --launch-profile https -- --initialize-admin
dotnet run --project src/UARMS.Server --launch-profile https
```
Replace the sample server/instance with the actual instance and ensure the SQL TLS certificate is trusted. A SQL Server authenticated connection string, if used, must be kept outside source control. Do not use a privileged database login for production.

- Development initialization uses EnsureCreated, not migrations. Do not point at an existing or official database. Switching providers does not migrate users.
- First administrator is created through an interactive console and cannot overwrite an existing admin.
- Identity enforces the password and lockout policy. Protected endpoints require bearer authentication; user creation requires Administrator.
- User creation and audit entry are atomic. The audit entry records actor, target and UTC time without passwords/tokens.
- Access tokens expire after 20 minutes and are held only in desktop memory. Sign-out clears the client token; no refresh or server-side revocation endpoint is implemented. Role changes, password reset, account disabling and enforced MFA are not implemented.
- Production hosting is blocked until proper migration history, deployment TLS, data-protection key management, session revocation, backup/recovery and authorization tests are ready.
- Users are shown up to 200 at a time in the initial admin view. Academic permissions will be enforced per corresponding feature as those endpoints are implemented.
