using System;
using System.Collections.Generic;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Scanner;

public class ImportError: IDatabaseEntity, IEntityDate
{
    public Guid Id { get; set; }

    public Guid ImportScanId { get; set; }
    public ImportScan ImportScan { get; set; }

    public required ImportErrorType Type { get; set; }
    /// <summary>
    /// What failed. The directory for directory scans, the external id (or name) of the series for integrations
    /// </summary>
    public required string Reference { get; set; }
    public required string Message { get; set; }
    public string? StackTrace { get; set; }

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }

    private ImportError() { }

    public static ImportError IntegrationFailure(string reference, Exception ex) => new()
    {
        Reference = reference,
        Message = ex.Message,
        StackTrace = ex.StackTrace,
        Type = ImportErrorType.IntegrationFailure
    };

    public static ImportError UnknownDirectory(string reference) => new()
    {
        Reference = reference,
        Message = "Could not find directory with such path",
        Type = ImportErrorType.UnknownDirectory
    };

    public static ImportError FromException(string reference, Exception ex) => new()
    {
        Reference = reference,
        Message = ex.Message,
        StackTrace = ex.StackTrace,
        Type = ImportErrorType.GenericException
    };

    public static ImportError MixedContentFormats(string reference, List<string> extensions) => new()
    {
        Reference = reference,
        Message = $"Mixed content formats: {string.Join(", ", extensions)}",
        Type = ImportErrorType.MixedContentFormats
    };

    public static ImportError FailedToParseContentFormat(string reference, string fileName) => new()
    {
        Reference = reference,
        Message = $"Failed to parse content format for file '{fileName}'",
        Type = ImportErrorType.FailedToParseContentFormat
    };

    public static ImportError FailedToParseSeries(string reference, string fileName) => new()
    {
        Reference = reference,
        Message = $"Failed to parse series for file '{fileName}'",
        Type = ImportErrorType.FailedToParseSeries
    };
}
