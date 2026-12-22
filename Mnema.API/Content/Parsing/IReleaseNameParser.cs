using System.Collections.Generic;
using Mnema.Models.Enums;

namespace Mnema.API.Content.Parsing;

public interface IReleaseNameParser
{
    ReleaseAttributes Parse(string name);
    ReleaseAttributes ParseFile(string fileName, string releaseTitle);
}

public sealed record ReleaseAttributes(IReadOnlyList<string> Groups, ReleaseSource Source);
