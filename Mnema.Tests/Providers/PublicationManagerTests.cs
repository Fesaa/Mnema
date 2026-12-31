using System;
using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Providers.Managers.Publication;
using Mnema.Services;
using Mnema.Tests.Common;
using NSubstitute;

namespace Mnema.Tests.Providers;

public sealed class PublicationManagerTests : IAsyncDisposable
{
    private const Provider TestProvider = Provider.Mangadex;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<string, TaskCompletionSource> _loading = [];
    private readonly IAcquisitionTracker _tracker = Substitute.For<IAcquisitionTracker>();
    private readonly ServiceProvider _services;
    private readonly IContentManager _manager;

    public PublicationManagerTests()
    {
        // Loads until it's stopped
        var resolver = Substitute.For<IMetadataResolver>();
        resolver.ResolveSeriesAsync(default, default!, default).ReturnsForAnyArgs(async call =>
        {
            Loading(call.Arg<MetadataBag>().GetKey(RequestConstants.ExternalIdKey)!).TrySetResult();
            await Task.Delay(System.Threading.Timeout.Infinite, call.Arg<CancellationToken>());
            return (Series?)null;
        });

        var settings = Substitute.For<ISettingsService>();
        settings.GetSettingAsync(ServerSettingKeys.DownloadDir, Arg.Any<CancellationToken>()).Returns("downloads");

        var col = new ServiceCollection();
        col.AddSingleton(new ApplicationConfiguration { BaseDir = "library" });
        col.AddSingleton(TestMetrics.Download());
        col.AddSingleton(Substitute.For<ILogger<Publication>>());
        col.AddSingleton(Substitute.For<ILogger<PublicationManager>>());
        col.AddSingleton(Substitute.For<IConnectionService>());
        col.AddSingleton(Substitute.For<IFileSystem>());
        col.AddSingleton(Substitute.For<IMessageService>());
        col.AddSingleton(_tracker);
        col.AddSingleton(Substitute.For<ICleanupService>());
        col.AddSingleton(Substitute.For<IMonitoredSeriesService>());
        col.AddKeyedSingleton<IContentManager, PublicationManager>(TestProvider);
        col.AddKeyedSingleton(TestProvider, Substitute.For<IRepository>());
        col.AddSingleton(Substitute.For<IHttpClientFactory>());
        col.AddSingleton(settings);
        col.AddSingleton(Substitute.For<IUnitOfWork>());
        col.AddSingleton(Substitute.For<IScannerService>());
        col.AddSingleton(Substitute.For<IMetadataService>());
        col.AddSingleton(Substitute.For<INamingService>());
        col.AddKeyedSingleton(TestProvider, Substitute.For<IIoHandler>());
        col.AddSingleton(resolver);
        col.AddSingleton<IParserService>(new ParserService());

        _services = col.BuildServiceProvider();
        _manager = _services.GetRequiredKeyedService<IContentManager>(TestProvider);
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    [Fact]
    public async Task StoppingWhileLoading_DoesNotBlockTheNextDownload()
    {
        await _manager.Download(Request("first"));
        await Loading("first").Task.WaitAsync(Timeout);

        await Stop("first");
        await _manager.Download(Request("second"));

        await Loading("second").Task.WaitAsync(Timeout);
        await _tracker.DidNotReceiveWithAnyArgs().Failed(default!, default!);
    }

    [Fact]
    public async Task StoppingWhileQueued_IsNeverLoaded()
    {
        await _manager.Download(Request("first"));
        await Loading("first").Task.WaitAsync(Timeout);
        await _manager.Download(Request("queued"));
        await _manager.Download(Request("last"));

        await Stop("queued");
        await Stop("first");

        await Loading("last").Task.WaitAsync(Timeout);
        Assert.False(Loading("queued").Task.IsCompleted);
    }

    private TaskCompletionSource Loading(string id)
        => _loading.GetOrAdd(id, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

    private Task Stop(string id)
        => _manager.StopDownload(new StopRequestDto { Provider = TestProvider, Id = id, DeleteFiles = true });

    private static DownloadRequestDto Request(string id) => new()
    {
        Provider = TestProvider,
        Id = id,
        BaseDir = "Manga",
        TempTitle = id,
        Metadata = new MetadataBag(),
    };
}
