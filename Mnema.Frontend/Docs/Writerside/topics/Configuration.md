# Configuration

Configuration follows the standard .NET pattern and can be done as follows
* **Configuration File:** `config/appsettings.json`, relative to the Mnema folder. In Docker this is `/Mnema/config/appsettings.json`, see [](Docker.md).
* **Environment Variables:** Provide settings directly via the environment.

You can use both at the same time, environment variables take priority.

A native install creates `config/appsettings.json` on first start with paths relative to the Mnema folder (`config/media`, `config/downloads` and `config/persistent`). The Docker image defaults to `/media`, `/downloads` and `/persistent` instead.

## Configuration Reference

> **Logging:** You can fully configure application logging using **Serilog** via the `Serilog` configuration section or corresponding environment variables.

| Variable (JSON Path)            |   | Description                                                                                                                                                                   |
|---------------------------------|:--|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| **Connections**                 |   |                                                                                                                                                                               |
| `ConnectionStrings:Redis`       |   | Connection string for the Redis cache.                                                                                                                                        |
| `ConnectionStrings:Postgres`    |   | Connection string for the PostgreSQL database.                                                                                                                                |
| `ConnectionStrings:Sqlite`      |   | Connection string for the Sqlite database, ensure this maps to a persistent location. Postgres takes priority. Example: `Data Source=/persistent/Mnema.db;` The ; is required | 
| **Authentication**              |   |                                                                                                                                                                               | |
| `NoAuthentication`              |   | Set the `true` if you wish to disable Authentication                                                                                                                          |
| `Authentication:Hardcover`      |   | Your hardcover ApiKey, required if you wish to use hardcover as a metadata provider                                                                                           |
| **Storage**                     |   |                                                                                                                                                                               |
| `Application:BaseDir`           |   | **Required.** The root directory for media storage.                                                                                                                           |
| `Application:DownloadDir`       |   | **Required.** The directory used for processing downloads.                                                                                                                    |
| `Application:PersistentStorage` |   | **Required.** The directory where Mnema will store data that must be persistet (Mangabaka index)                                                                              |
| `Application:Host`              |   | Host used to construct the calendar url. Not required unless you want the copy button to work                                                                                 |
| **System & Libs**               |   |                                                                                                                                                                               |
| `TZ`                            |   | Sets the system timezone for the runtime (e.g., `Europe/Brussels`).                                                                                                           |
| `AutoMapperLicense`             |   | Optional license key. Displays a warning on start if missing and not suppressed.                                                                                              |
| `Kerstel:Port`                  |   | Optionally set a custom port (default sot 8080)                                                                                                                               | |


<warning>
    When disabling authentication make sure Mnema is not publicly accessible
</warning>

---

### Key Mapping Rules

* **Nesting:** Use `__` (double underscore) to represent nested JSON objects in environment variables (e.g., `Authentication__Hardcover`).
* **Secrets:** Sensitive values like PostgreSQL strings and OIDC secrets should be injected via a secret management system.
