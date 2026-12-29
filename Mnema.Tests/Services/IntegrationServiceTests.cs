using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Database;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Services;
using NSubstitute;
using Xunit.Abstractions;

namespace Mnema.Tests.Services;

public class IntegrationServiceTests(ITestOutputHelper testOutputHelper): DatabaseTests(testOutputHelper)
{
    private readonly IConfigurationProvider _configurationProvider = Substitute.For<IConfigurationProvider>();
    private readonly IConnectionService _connectionService = Substitute.For<IConnectionService>();

    private async Task<(IntegrationService, SqliteMnemaDataContext)> Setup(bool testSucceeds)
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        _configurationProvider.GetFormControls(Arg.Any<CancellationToken>()).Returns([]);
        _configurationProvider.ValidateConfiguration(Arg.Any<MetadataBag>(), Arg.Any<CancellationToken>())
            .Returns(new ConfigurationValidationResponseDto(testSucceeds, testSucceeds ? null : "Rejected"));

        var services = new ServiceCollection()
            .AddKeyedSingleton(IntegrationType.Kavita, _configurationProvider)
            .BuildServiceProvider();

        return (new IntegrationService(Substitute.For<ILogger<IntegrationService>>(), unitOfWork, services, _connectionService), context);
    }

    private static async Task<Integration> AddLocked(SqliteMnemaDataContext context, TimeSpan age)
    {
        var integration = new Integration
        {
            Name = "Kavita",
            Type = IntegrationType.Kavita,
            IsFailed = true,
            FailedAt = DateTime.UtcNow - age,
            FailedMessage = "Old failure",
            Metadata = new MetadataBag(),
        };
        context.Integrations.Add(integration);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        return integration;
    }

    private static IntegrationDto Dto(Guid id = default) => new()
    {
        Id = id,
        Name = "Kavita",
        Type = IntegrationType.Kavita,
        Metadata = new MetadataBag(),
    };

    private static Task<Integration> Load(SqliteMnemaDataContext context) => context.Integrations.AsNoTracking().SingleAsync();

    [Fact]
    public async Task Save_FailingTest_SavesAndLocksWithMessage()
    {
        var (service, context) = await Setup(testSucceeds: false);

        await service.UpdateIntegrationAsync(Dto(), CancellationToken.None);

        var saved = await Load(context);
        Assert.True(saved.IsFailed);
        Assert.NotNull(saved.FailedAt);
        Assert.Equal("Rejected", saved.FailedMessage);
        _connectionService.Received(1).CommunicateIntegrationEvent(Arg.Any<Integration>());
        await _configurationProvider.Received(1).ReloadConfiguration(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Save_PassingTest_ReleasesTheLock()
    {
        var (service, context) = await Setup(testSucceeds: true);
        var integration = await AddLocked(context, TimeSpan.FromMinutes(5));

        await service.UpdateIntegrationAsync(Dto(integration.Id), CancellationToken.None);

        var saved = await Load(context);
        Assert.False(saved.IsFailed);
        Assert.Null(saved.FailedAt);
        Assert.Null(saved.FailedMessage);
    }

    [Fact]
    public async Task Save_FailingAgain_UpdatesTheMessageWithoutNotifying()
    {
        var (service, context) = await Setup(testSucceeds: false);
        var integration = await AddLocked(context, TimeSpan.FromMinutes(5));

        await service.UpdateIntegrationAsync(Dto(integration.Id), CancellationToken.None);

        Assert.Equal("Rejected", (await Load(context)).FailedMessage);
        _connectionService.DidNotReceive().CommunicateIntegrationEvent(Arg.Any<Integration>());
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(61, false)]
    public async Task ReleaseExpiredLock_KeepsNewerLocks(int ageInMinutes, bool locked)
    {
        var (service, context) = await Setup(testSucceeds: true);
        var integration = await AddLocked(context, TimeSpan.FromMinutes(ageInMinutes));

        await service.ReleaseExpiredLock(integration.Id, CancellationToken.None);

        Assert.Equal(locked, (await Load(context)).IsFailed);
    }
}
