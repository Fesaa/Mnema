namespace Mnema.API.Data;

/// <summary>
/// The moment during startup at which a <see cref="IManualMigration"/> runs. Stages run in the order they're declared
/// </summary>
public enum MigrationStage
{
    /// <summary>
    /// Before the EF Core migrations are applied. Skipped, but marked as completed, on fresh installs
    /// </summary>
    /// <remarks>
    /// The schema is still that of the previously installed version. Do not query entities, use raw SQL.
    /// When upgrading from a version without migration history, completion is only recorded after the EF Core migrations
    /// succeeded. Migrations in this stage must be safe to run again
    /// </remarks>
    BeforeDatabaseMigration = 0,
    /// <summary>
    /// The schema is up to date, default data (settings, preferences, providers) may be missing
    /// </summary>
    AfterDatabaseMigration = 1,
    /// <summary>
    /// The schema is up to date, and default data is present
    /// </summary>
    AfterSeed = 2,
}
