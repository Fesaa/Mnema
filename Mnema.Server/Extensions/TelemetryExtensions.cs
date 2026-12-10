using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Metrics;
using Mnema.Common;
using Mnema.Common.Metrics;
using Mnema.Server.Metrics;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

namespace Mnema.Server.Extensions;

public static class TelemetryExtensions
{
    public const string MetricsPortKey = "Metrics:Port";

    private static readonly string[] BuiltInMeters =
    [
        "Microsoft.AspNetCore.Hosting",
        "Microsoft.AspNetCore.Server.Kestrel",
        "Microsoft.AspNetCore.Routing",
        "Microsoft.AspNetCore.Diagnostics",
        "Microsoft.AspNetCore.RateLimiting",
        "Microsoft.AspNetCore.Http.Connections",
        "System.Net.Http",
        "System.Net.NameResolution",
        "System.Runtime",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
    ];

    extension(IConfiguration configuration)
    {
        public int? MetricsPort => configuration.GetValue<int?>(MetricsPortKey);
    }

    extension(IServiceCollection services)
    {
        public void AddMnemaTelemetry(IConfiguration configuration)
        {
            services.AddMetrics();
            services.AddSingleton<JobMetrics>();
            services.AddSingleton<SearchMetrics>();
            services.AddSingleton<ReleaseMetrics>();
            services.AddSingleton<DownloadMetrics>();
            services.AddSingleton<ImportMetrics>();

            if (configuration.MetricsPort == null) return;

            services.AddOpenTelemetry()
                .ConfigureResource(resource => resource.AddService(BuildInfo.AppName, serviceVersion: BuildInfo.Version.ToString()))
                .WithMetrics(metrics => metrics
                    .AddMeter(MnemaMetrics.MeterName)
                    .AddMeter(BuiltInMeters)
                    .AddPrometheusExporter());
        }
    }

    extension(IApplicationBuilder app)
    {
        public void UseMnemaMetricsPort(IConfiguration configuration)
        {
            var port = configuration.MetricsPort;
            if (port == null) return;

            app.MapWhen(ctx => ctx.Connection.LocalPort == port, metricsApp =>
            {
                metricsApp.UseOpenTelemetryPrometheusScrapingEndpoint();
                metricsApp.Run(ctx =>
                {
                    ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
                });
            });
        }
    }
}
