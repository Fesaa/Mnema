using System.Collections.Generic;

namespace Mnema.Models.DTOs.Content;

public sealed record ReleasePage(List<FeedRelease> Releases, bool HasMore);
