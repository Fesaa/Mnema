using System;

namespace Mnema.Models.DTOs.Content;

public enum CreateMonitoredSeriesFailure
{
    /// <summary>
    /// A series with the same external id or title is already monitored
    /// </summary>
    Duplicate = 0,

    /// <summary>
    /// The metadata is not valid for a monitored series
    /// </summary>
    InvalidMetadata = 1,
}

public readonly record struct CreateMonitoredSeriesResult(Guid? Id, CreateMonitoredSeriesFailure? Failure)
{
    public static CreateMonitoredSeriesResult Created(Guid id) => new(id, null);

    public static CreateMonitoredSeriesResult Failed(CreateMonitoredSeriesFailure failure) => new(null, failure);
}
