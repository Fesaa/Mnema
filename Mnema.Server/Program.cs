using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Releases;
using Mnema.Common;
using Mnema.Database;
using Mnema.Models.Internal;
using Mnema.Server.Extensions;
using Mnema.Server.Logging;
using Mnema.Server.ManualMigrations;
using NetVips;
using Serilog;
using Serilog.Templates;
using Log = Serilog.Log;

namespace Mnema.Server;

public class Program
{
    public static async Task Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Log.Logger = new LoggerConfiguration()
            .WriteTo.Console(new ExpressionTemplate(SerilogOptions.OutputTemplate))
            .MinimumLevel
            .Information()
            .CreateBootstrapLogger();

        HandleFirstRunConfiguration();
        PrintStartUp();
        InitNetVips();

        try
        {
            var host = CreateHostBuilder(args).Build();

            if (!await MigrateDatabase(host.Services))
                return;

            await host.RunAsync();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Mnema uncounted an exceptions");
        }
        finally
        {
            await Log.CloseAndFlushAsync();
        }
    }

    private static async Task<bool> MigrateDatabase(IServiceProvider rootServices)
    {
        using var scope = rootServices.CreateScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILogger<Program>>();

        try
        {
            var context = services.GetRequiredService<MnemaDataContext>();

            if ((await context.Database.GetPendingMigrationsAsync()).Any())
            {
                logger.LogInformation("Migrating database to latest schema");

                await context.Database.MigrateAsync();

                logger.LogInformation("Database has been migrated, starting Mnema");
            }

            await new MigrateServerSettingsToNamedKeys().RunAsync(services, context, logger);

            await new MigrateSubscriptionsToMonitoredSeries().RunAsync(services, context, logger);
            await new PinMonitoredSeriesTitles().RunAsync(services, context, logger);

            await context.SeedDatabase();

            await new MigrateMetadataProviderSettings().RunAsync(services, context, logger);
            await new RemoveObsoleteServerSettings().RunAsync(services, context, logger);
            await new SetDefaultNamingPreferences().RunAsync(services, context, logger);
            await new MetadataFieldMappingsMigration().RunAsync(services, context, logger);
            await new MigrateLinkPreferences().RunAsync(services, context, logger);
            await new MigrateValidTitles().RunAsync(services, context, logger);
            await new ManualMigrateKavitaIntegration().RunAsync(services, context, logger);
            await new MigrateKavitaPathMappings().RunAsync(services, context, logger);
            await new MigrateImportScansRole().RunAsync(services, context, logger);
            await new SetHardcoverEditionLanguagesDefault().RunAsync(services, context, logger);
            await new MigrateContentReleasesToAcquiredReleases().RunAsync(services, context, logger);
            await new MigrateMadokamiToProviderSettings().RunAsync(services, context, logger);

            await services.GetRequiredService<IAcquisitionTracker>().FailInterrupted(DateTime.UtcNow);

            // Without Postgres, jobs are kept in memory and won't continue on restart
            var configuration = services.GetRequiredService<IConfiguration>();
            if (string.IsNullOrEmpty(configuration.GetConnectionString(ConfigurationKeys.PostgresConnectionKey)))
            {
                await services.GetRequiredService<IUploadService>().RemoveInterrupted(CancellationToken.None);
                await services.GetRequiredService<IAcquisitionTracker>().RemoveLostTorrents();
            }
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "An exception occured while migrating the database. Mnema will not start");
            return false;
        }

        return true;
    }

    private static IHostBuilder CreateHostBuilder(string[] args)
    {
        return Host.CreateDefaultBuilder(args)
            .UseSerilog((context, _, config) => { SerilogOptions.CreateConfig(context, config); })
            .ConfigureAppConfiguration((ctx, conf) =>
            {
                conf.Sources.Clear();

                var env = ctx.HostingEnvironment;
                conf.AddJsonFile("config/appsettings.json", true, false)
                    .AddJsonFile($"config/appsettings.{env.EnvironmentName}.json",
                        true, false)
                    .AddEnvironmentVariables();
            })
            .ConfigureWebHostDefaults(builder =>
            {
                builder.ConfigureKestrel((ctx, options) =>
                {
                    var port = ctx.Configuration.GetValue<int?>("Kestrel:Port") ?? 8080;

                    options.ListenAnyIP(port, lo => lo.Protocols = HttpProtocols.Http1);

                    if (ctx.Configuration.MetricsPort is { } metricsPort)
                    {
                        options.ListenAnyIP(metricsPort, lo => lo.Protocols = HttpProtocols.Http1);
                    }
                });
                builder.UseStartup<Startup>();
            });
    }

    private static void HandleFirstRunConfiguration()
    {
        var cwd = Directory.GetCurrentDirectory();

        var configDirectory = Path.Join(cwd, "config");

        var seedName = BuildInfo.IsDocker ? "appsettings.docker.json" : "appsettings.native.json";
        var seed = Path.Join(cwd, seedName);
        var actual = Path.Join(cwd, "config/appsettings.json");

        if (!Directory.Exists(configDirectory))
        {
            Directory.CreateDirectory(configDirectory);
        }

        if (File.Exists(seed) && !File.Exists(actual))
        {
            File.Move(seed, actual);
        }
    }

    /// <summary>
    /// Ensure NetVips does not cache
    /// </summary>
    /// <remarks>https://github.com/kleisauke/net-vips/issues/6#issuecomment-394379299</remarks>
    private static void InitNetVips()
    {
        Cache.Max = 0;
        Cache.MaxFiles = 0;
    }

    private static void PrintStartUp()
    {
        Console.WriteLine($"  {BuildInfo.AppName} v{BuildInfo.Version}");
        Console.WriteLine($"  Runtime:  {BuildInfo.FrameworkDescription}");
        Console.WriteLine($"  OS:       {RuntimeInformation.OSDescription}");
        Console.WriteLine();
    }
}
