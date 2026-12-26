using System.IO.Abstractions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Services.Parsing;
using Mnema.Services.Releases;
using NSubstitute;
using Xunit.Abstractions;

namespace Mnema.Tests.Services.Releases;

public class UpgradeServiceTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    [Theory]
    [InlineData(AcquisitionOrigin.Feed, false)]
    [InlineData(AcquisitionOrigin.Search, false)]
    [InlineData(AcquisitionOrigin.Manual, true)]
    public async Task MayReplace_UnknownFile_OnlyByHand(AcquisitionOrigin origin, bool expected)
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var release = new AcquiredRelease
        {
            Provider = Provider.Nyaa, ReleaseId = "a", ExternalId = "a", Title = "Spice and Wolf v01", Origin = origin, State = AcquisitionState.Pending,
            Files = [new AcquiredFile { FileName = "v1.cbz", SourcePath = "v1.cbz", VolumeMarker = "1", ChapterMarker = string.Empty, State = AcquiredFileState.Pending }],
        };
        ctx.AcquiredReleases.Add(release);
        await ctx.SaveChangesAsync();

        var service = new UpgradeService(NullLogger<UpgradeService>.Instance, unitOfWork, new ReleaseNameParser(),
            Substitute.For<IFileSystem>(), new ApplicationConfiguration());

        Assert.Equal(expected, await service.MayReplace(release.Id, "v1.cbz", "Manga/v1.cbz"));
    }
}
