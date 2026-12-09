using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Metrics;

namespace Mnema.Tests.Common;

internal static class TestMetrics
{
    public static readonly IMeterFactory MeterFactory = new ServiceCollection()
        .AddMetrics()
        .BuildServiceProvider()
        .GetRequiredService<IMeterFactory>();

    public static DownloadMetrics Download() => new(MeterFactory);

    public static ReleaseMetrics Release() => new(MeterFactory);

    public static ImportMetrics Import() => new(MeterFactory);
}
