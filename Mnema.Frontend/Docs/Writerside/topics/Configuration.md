# Configuration

Some of Mnema's configuration can only be via the `appsettings.json` or environment variables. These are generally expected to not change over time.

> **Logging:** You can fully configure application logging using **Serilog** via the `Serilog` configuration section or corresponding environment variables.

Defaults differ between Docker and a native install, so each category lists both. `N/A` means the setting is unset by default.

## Connections

| Variable (JSON Path)         | Docker                             | Native                                   | Description                                                                                                                      |
|------------------------------|------------------------------------|------------------------------------------|----------------------------------------------------------------------------------------------------------------------------------|
| `ConnectionStrings:Redis`    | N/A                                | N/A                                      | Connection string for the Redis cache.                                                                                           |
| `ConnectionStrings:Postgres` | N/A                                | N/A                                      | Connection string for the PostgreSQL database. Takes priority over Sqlite.                                                       |
| `ConnectionStrings:Sqlite`   | `Data Source=/persistent/Mnema.db` | `Data Source=config/persistent/Mnema.db` | Connection string for the Sqlite database, ensure this maps to a persistent location. Example: `Data Source=/persistent/Mnema.db;` The `;` is required. |

## Authentication

| Variable (JSON Path)       | Docker  | Native  | Description                                                                          |
|----------------------------|---------|---------|--------------------------------------------------------------------------------------|
| `NoAuthentication`         | `false` | `false` | Set to `true` if you wish to disable Authentication.                                 |
| `Authentication:Hardcover` | N/A     | N/A     | Your hardcover ApiKey, required if you wish to use hardcover as a metadata provider. |
| `Authentication:AniList`   | N/A     | N/A     | Optional AniList access token. Banners from AniList work without it.                 |

<warning>
    When disabling authentication make sure Mnema is not publicly accessible
</warning>

## Storage

| Variable (JSON Path)            | Docker        | Native              | Description                                                                                                                              |
|---------------------------------|---------------|---------------------|------------------------------------------------------------------------------------------------------------------------------------------|
| `Application:BaseDir`           | `/media`      | *empty*             | The root directory for media storage. When empty, the whole file system is accessible (every drive on Windows) and paths are absolute.  |
| `Application:PersistentStorage` | `/persistent` | `config/persistent` | The directory where Mnema will store data that must be persisted (Mangabaka index).                                                      |

## System & Libs

| Variable (JSON Path) | Docker          | Native          | Description                                                                      |
|----------------------|-----------------|-----------------|----------------------------------------------------------------------------------|
| `TZ`                 | System timezone | System timezone | Sets the system timezone for the runtime (e.g., `Europe/Brussels`).              |
| `AutoMapperLicense`  | N/A             | N/A             | Optional license key. Displays a warning on start if missing and not suppressed. |
| `Kestrel:Port`       | `8080`          | `8080`          | Optionally set a custom port.                                                    |

<note>
    Nesting: Use `__` (double underscore) to represent nested JSON objects in environment variables (e.g., `Authentication__Hardcover`).
</note>
