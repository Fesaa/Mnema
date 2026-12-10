namespace Mnema.Models.Enums;

public enum ImportResultStatus
{
    Queued = 0,
    Rejected = 1,
    Imported = 2,
    /// <summary>
    /// Already monitored, nothing to import
    /// </summary>
    Skipped = 3,
}
