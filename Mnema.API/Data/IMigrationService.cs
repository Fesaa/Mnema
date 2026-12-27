using System.Threading;
using System.Threading.Tasks;

namespace Mnema.API.Data;

public interface IMigrationService
{
    Task MigrateAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// A one time migration, must be annotated with <see cref="ManualMigrationAttribute"/> to be picked up
/// </summary>
public interface IManualMigration
{
    /// <summary>
    /// Execute the migration logic. Handle your own exceptions, an uncaught exception prevents Mnema from starting
    /// </summary>
    Task RunAsync(CancellationToken cancellationToken);
}
