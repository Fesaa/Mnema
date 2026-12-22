using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Services.Parsing;
using Mnema.Services.Releases;
using Xunit.Abstractions;

namespace Mnema.Tests.Services.Releases;

public class ReleaseProfileServiceTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    [Fact]
    public async Task Save_KeepsRules_AndOnlyOneDefault()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        var first = await service.Save(Profile("First"));
        ctx.ChangeTracker.Clear();
        var second = await service.Save(Profile("Second"));
        ctx.ChangeTracker.Clear();

        var profiles = await unitOfWork.ReleaseProfileRepository.GetAllDtos();
        Assert.Equal([second], profiles.Where(p => p.IsDefault).Select(p => p.Id));
        Assert.Equal(["JXL", "JPEG-XL"], profiles[0].Rules.Single().Conditions.Single().Values);

        var update = Profile("Renamed");
        update.Id = first;
        update.Rules.Clear();
        Assert.Equal(first, await service.Save(update));
        ctx.ChangeTracker.Clear();

        var updated = await ctx.ReleaseProfiles.SingleAsync(p => p.IsDefault);
        Assert.Equal((first, "Renamed", 0), (updated.Id, updated.Name, updated.Rules.Count));
    }

    [Fact]
    public async Task Save_InvalidOrUnknown_Throws()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        var invalid = Profile("Invalid");
        invalid.Rules[0].Conditions[0].Operator = RuleOperator.Between;
        await Assert.ThrowsAsync<BadRequestException>(() => service.Save(invalid));

        var unknown = Profile("Unknown");
        unknown.Id = Guid.NewGuid();
        await Assert.ThrowsAsync<NotFoundException>(() => service.Save(unknown));

        Assert.False(await ctx.ReleaseProfiles.AnyAsync());
    }

    [Fact]
    public async Task GetKnownGroups_ReturnsEachGroupOnce()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        ctx.AcquiredReleases.Add(new AcquiredRelease
        {
            Provider = Provider.Nyaa,
            ReleaseId = "a",
            ExternalId = "a",
            Title = "Series v01-03 (Oak)",
            Origin = AcquisitionOrigin.Feed,
            State = AcquisitionState.Imported,
            Files = new[] { "Series v01 (1r0n).cbz", "Series v02 (1R0N).cbz", "Series v03.cbz" }
                .Select(f => new AcquiredFile { FileName = f, SourcePath = f, State = AcquiredFileState.Imported })
                .ToList(),
        });
        await ctx.SaveChangesAsync();

        Assert.Equal(["1r0n", "Oak"], await CreateService(unitOfWork).GetKnownGroups(), StringComparer.OrdinalIgnoreCase);
    }

    private static ReleaseProfileService CreateService(IUnitOfWork unitOfWork) => new(unitOfWork, new ReleaseNameParser());

    private static ReleaseProfileDto Profile(string name) => new()
    {
        Name = name,
        IsDefault = true,
        Rules =
        [
            new ReleaseRule
            {
                Name = "No JXL",
                Action = RuleAction.Reject,
                Conditions = [new RuleCondition { Field = RuleField.Name, Operator = RuleOperator.Contains, Values = ["JXL", "JPEG-XL"] }],
            },
        ],
    };
}
