using System;
using Mnema.Common;

namespace Mnema.Models.DTOs.Content;

public sealed record ScheduledSeries(Guid Id, string Title, string ExternalId, string? CoverUrl, MetadataBag Metadata);
