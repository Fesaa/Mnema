namespace Mnema.Models.Enums;

/// <summary>
/// Where an import scan found its series
/// </summary>
public enum ImportScanSource
{
    /// <summary>
    /// Scanned from a directory on disk, see <c>ImportScan.RootDir</c>
    /// </summary>
    Directory = 0,
    /// <summary>
    /// Read from an Integration, see <c>ImportScan.IntegrationId</c>
    /// </summary>
    Integration = 1,
}
