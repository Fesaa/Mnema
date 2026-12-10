using Mnema.Models.Enums;

namespace Mnema.API.Content.Parsing;

public interface IGroupedReleaseDetector
{
    bool IsGroupedRelease(Provider provider, string releaseName);
}
