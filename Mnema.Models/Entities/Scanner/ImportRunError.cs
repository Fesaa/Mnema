using System;
using System.Collections.Generic;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Scanner;

public class ImportRunError: IDatabaseEntity, IEntityDate
{
    public Guid Id { get; set; }

    public Guid ImportRunId { get; set; }
    public ImportRun ImportRun { get; set; }

    public required ImportRunErrorType Type { get; set; }
    /// <summary>
    /// What failed. The directory for directory scans, the external id (or name) of the series for integrations
    /// </summary>
    public required string Reference { get; set; }
    public required string Message { get; set; }
    public string? StackTrace { get; set; }

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }

    private ImportRunError() { }

    public static ImportRunError IntegrationFailure(string reference, Exception ex) => new()
    {
        Reference = reference,
        Message = ex.Message,
        StackTrace = ex.StackTrace,
        Type = ImportRunErrorType.IntegrationFailure
    };

    public static ImportRunError UnknownDirectory(string reference) => new()
    {
        Reference = reference,
        Message = "Could not find directory with such path",
        Type = ImportRunErrorType.UnknownDirectory
    };

    public static ImportRunError FromException(string reference, Exception ex) => new()
    {
        Reference = reference,
        Message = ex.Message,
        StackTrace = ex.StackTrace,
        Type = ImportRunErrorType.GenericException
    };

    public static ImportRunError MixedContentFormats(string reference, List<string> extensions) => new()
    {
        Reference = reference,
        Message = $"Mixed content formats: {string.Join(", ", extensions)}",
        Type = ImportRunErrorType.MixedContentFormats
    };

    public static ImportRunError FailedToParseContentFormat(string reference, string fileName) => new()
    {
        Reference = reference,
        Message = $"Failed to parse content format for file '{fileName}'",
        Type = ImportRunErrorType.FailedToParseContentFormat
    };

    public static ImportRunError FailedToParseSeries(string reference, string fileName) => new()
    {
        Reference = reference,
        Message = $"Failed to parse series for file '{fileName}'",
        Type = ImportRunErrorType.FailedToParseSeries
    };
}
