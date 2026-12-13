using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Models.Entities.Content;
using Mnema.Services;
using Mnema.Tests.Common;
using NSubstitute;
using Xunit.Abstractions;

namespace Mnema.Tests.Services;

public class ImportRunServiceTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    private static ImportRunService CreateService(IUnitOfWork unitOfWork, IIntegrationImporter? importer = null)
    {
        var services = new ServiceCollection();
        if (importer != null) services.AddKeyedSingleton(IntegrationType.Kavita, importer);

        return new ImportRunService(unitOfWork, services.BuildServiceProvider());
    }

    [Fact]
    public async Task GetImportableIntegrations_AreConfiguredWithAnImporter()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        context.Integrations.Add(new Integration { Name = "Q", Type = IntegrationType.QBittorrent, Metadata = new MetadataBag() });
        await context.SaveChangesAsync();

        var without = CreateService(unitOfWork, Substitute.For<IIntegrationImporter>());
        Assert.Empty(await without.GetImportableIntegrations(CancellationToken.None));

        context.Integrations.Add(new Integration { Name = "K", Type = IntegrationType.Kavita, Metadata = new MetadataBag() });
        await context.SaveChangesAsync();

        Assert.Equal([IntegrationType.Kavita], await without.GetImportableIntegrations(CancellationToken.None));

        var noImporter = CreateService(unitOfWork);
        Assert.Empty(await noImporter.GetImportableIntegrations(CancellationToken.None));
    }

    [Fact]
    public async Task StartIntegrationImport_ValidatesFirst()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var importer = Substitute.For<IIntegrationImporter>();
        importer.Validate(Arg.Any<MetadataBag>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new BadRequestException("Select a library")));
        var service = CreateService(unitOfWork, importer);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            service.StartIntegrationImport(IntegrationType.Kavita, new MetadataBag(), CancellationToken.None));

        await importer.DidNotReceiveWithAnyArgs().Import(default!, default);
    }

    [Fact]
    public async Task StartIntegrationImport_WithoutImporter_IsRefused()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            service.StartIntegrationImport(IntegrationType.QBittorrent, new MetadataBag(), CancellationToken.None));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            service.GetImportForm(IntegrationType.QBittorrent, CancellationToken.None));
    }

    [Fact]
    public async Task RunIntegrationImport_ImportsWithTheKeyedService()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var importer = Substitute.For<IIntegrationImporter>();
        var service = CreateService(unitOfWork, importer);
        var metadata = new MetadataBag();

        await service.RunIntegrationImport(IntegrationType.Kavita, metadata, CancellationToken.None);

        await importer.Received(1).Import(metadata, Arg.Any<CancellationToken>());
    }
}
