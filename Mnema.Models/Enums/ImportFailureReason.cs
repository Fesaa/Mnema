namespace Mnema.Models.Enums;

/// <summary>
/// Why an <see cref="Entities.Scanner.ImportCandidate"/> could not be imported
/// </summary>
public enum ImportFailureReason
{
    /// <summary>
    /// Something unexpected went wrong, see the logs
    /// </summary>
    Unexpected = 0,

    /// <summary>
    /// The candidate does not exist (anymore)
    /// </summary>
    NotFound = 1,

    /// <summary>
    /// The candidate was imported or skipped already
    /// </summary>
    AlreadyHandled = 2,

    /// <summary>
    /// A series with the same external id or title is already monitored
    /// </summary>
    AlreadyMonitored = 3,

    /// <summary>
    /// The directory of the series is unknown, so it can only be imported manually
    /// </summary>
    UnknownDirectory = 4,

    MissingSeriesName = 5,

    /// <summary>
    /// Neither a Hardcover nor a MangaBaka id is known
    /// </summary>
    MissingProviderId = 6,

    /// <summary>
    /// The metadata of the source is not valid for a monitored series
    /// </summary>
    InvalidMetadata = 7,
}
