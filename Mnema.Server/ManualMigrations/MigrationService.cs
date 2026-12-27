using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.Database;
using Mnema.Models.Entities;

namespace Mnema.Server.ManualMigrations;

internal sealed record DiscoveredMigration(Type Type, ManualMigrationAttribute Metadata);

public class MigrationService: IMigrationService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MigrationService> _logger;
    private readonly IReadOnlyList<DiscoveredMigration> _migrations;

    public MigrationService(IServiceScopeFactory scopeFactory, ILogger<MigrationService> logger)
        : this(scopeFactory, logger, Discover(typeof(MigrationService).Assembly.GetTypes()))
    {
    }

    private MigrationService(IServiceScopeFactory scopeFactory, ILogger<MigrationService> logger, IReadOnlyList<DiscoveredMigration> migrations)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _migrations = migrations;
    }

    private static IReadOnlyList<DiscoveredMigration> Discover(IEnumerable<Type> types)
    {
        return types
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IManualMigration)))
            .Select(t => (Type: t, Metadata: t.GetCustomAttribute<ManualMigrationAttribute>()))
            .Where(m => m.Metadata is not null)
            .Select(m => new DiscoveredMigration(m.Type, m.Metadata!))
            .OrderBy(m => m.Metadata.Stage)
            .ThenBy(m => m.Metadata.Order)
            .ThenBy(m => m.Metadata.Name, StringComparer.Ordinal)
            .ToList();
    }

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        var unrecorded = await RunBeforeDatabaseMigration(cancellationToken);

        await ApplySchemaMigrations(unrecorded, cancellationToken);

        await RunStage(MigrationStage.AfterDatabaseMigration, cancellationToken);

        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<MnemaDataContext>().SeedDatabase();
        }

        await RunStage(MigrationStage.AfterSeed, cancellationToken);
    }

    private async Task<IReadOnlyList<string>> RunBeforeDatabaseMigration(CancellationToken cancellationToken)
    {
        var migrations = ForStage(MigrationStage.BeforeDatabaseMigration);
        if (migrations.Count == 0) return [];

        bool isFreshInstall;
        bool hasHistory;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<MnemaDataContext>();

            isFreshInstall = !(await ctx.Database.GetAppliedMigrationsAsync(cancellationToken)).Any();
            hasHistory = !isFreshInstall && await HistoryTableExists(ctx, cancellationToken);
        }


        if (isFreshInstall)
        {
            return migrations.Select(m => m.Metadata.Name).ToList();
        }

        if (hasHistory)
        {
            await RunStage(MigrationStage.BeforeDatabaseMigration, cancellationToken);
            return [];
        }

        foreach (var migration in migrations)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            await Execute(migration, scope.ServiceProvider, cancellationToken);
        }

        return migrations.Select(m => m.Metadata.Name).ToList();
    }

    private async Task ApplySchemaMigrations(IReadOnlyList<string> unrecorded, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var ctx = scope.ServiceProvider.GetRequiredService<MnemaDataContext>();

        if ((await ctx.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
        {
            _logger.LogInformation("Migrating database to latest schema");

            await ctx.Database.MigrateAsync(cancellationToken);

            _logger.LogInformation("Database has been migrated");
        }

        if (unrecorded.Count == 0) return;

        ctx.ManualMigrationHistory.AddRange(unrecorded.Select(name => new ManualMigrationHistory { Name = name }));
        await ctx.SaveChangesAsync(cancellationToken);
    }

    private async Task RunStage(MigrationStage stage, CancellationToken cancellationToken)
    {
        foreach (var migration in ForStage(stage))
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var ctx = scope.ServiceProvider.GetRequiredService<MnemaDataContext>();
            var name = migration.Metadata.Name;

            if (await ctx.ManualMigrationHistory.AnyAsync(m => m.Name == name, cancellationToken)) continue;

            await Execute(migration, scope.ServiceProvider, cancellationToken);

            ctx.ManualMigrationHistory.Add(new ManualMigrationHistory { Name = name });
            await ctx.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task Execute(DiscoveredMigration migration, IServiceProvider services, CancellationToken cancellationToken)
    {
        var name = migration.Metadata.Name;

        _logger.LogCritical("Running {MigrationName} migration - Please be patient, this may take some time. This is not an error", name);

        var instance = (IManualMigration)ActivatorUtilities.CreateInstance(services, migration.Type);
        await instance.RunAsync(cancellationToken);

        _logger.LogCritical("Running {MigrationName} migration - Completed. This is not an error", name);
    }

    private List<DiscoveredMigration> ForStage(MigrationStage stage)
    {
        return _migrations.Where(m => m.Metadata.Stage == stage).ToList();
    }

    private static async Task<bool> HistoryTableExists(MnemaDataContext ctx, CancellationToken cancellationToken)
    {
        var query = ctx.Database.IsNpgsql()
            ? ctx.Database.SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = 'ManualMigrationHistory'""")
            : ctx.Database.SqlQuery<int>($"""SELECT COUNT(*) AS "Value" FROM sqlite_master WHERE type = 'table' AND name = 'ManualMigrationHistory'""");

        return await query.SingleAsync(cancellationToken) > 0;
    }
}
