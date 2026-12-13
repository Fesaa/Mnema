namespace Mnema.Models.Enums;

/// <summary>
/// Where an import scan found its series
/// </summary>
public enum ImportSource
{
    /// <summary>
    /// Scanned from a directory on disk, see <c>ImportRun.RootDir</c>
    /// </summary>
    Directory = 0,
    /// <summary>
    /// Read from an Integration, see <c>ImportRun.IntegrationId</c>
    /// </summary>
    Integration = 1,
}
