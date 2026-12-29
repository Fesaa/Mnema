using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Parsing;
using Mnema.Common;
using Mnema.Database.Extensions;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Authentication;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Database;

public class MnemaDataContext : DbContext, IDataProtectionKeyContext
{

    private readonly IDataProtectionProvider  _protector;

    public MnemaDataContext(DbContextOptions options) : base(options)
    {
        _protector = options.GetExtension<CoreOptionsExtension>()?
                         .ApplicationServiceProvider?
                         .GetRequiredService<IDataProtectionProvider>()
                     ?? throw new ArgumentNullException(nameof(_protector));

        ChangeTracker.Tracked += OnEntityTracked;
        ChangeTracker.StateChanged += OnEntityStateChanged;
    }

    public DbSet<Preferences> Preferences { get; set; }
    public DbSet<Page> Pages { get; set; }
    [Obsolete("Use MonitoredSeries")]
    public DbSet<Subscription> Subscriptions { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<ServerSetting> ServerSettings { get; set; }
    public DbSet<Connection> Connections { get; set; }
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; }
    [Obsolete("Use AcquiredReleases")]
    public DbSet<ContentRelease> ContentReleases { get; set; }
    public DbSet<AcquiredRelease> AcquiredReleases { get; set; }
    public DbSet<AcquiredFile> AcquiredFiles { get; set; }
    public DbSet<ChapterPurchase> ChapterPurchases { get; set; }
    public DbSet<ReleaseProfile> ReleaseProfiles { get; set; }
    public DbSet<Integration> Integrations { get; set; }
    public DbSet<MonitoredSeries> MonitoredSeries { get; set; }
    public DbSet<MonitoredChapter> MonitoredChapters { get; set; }
    public DbSet<SearchTitle> SearchTitles { get; set; }
    public DbSet<ManualMigrationHistory> ManualMigrationHistory { get; set; }
    public DbSet<AuthKey> AuthKeys { get; set; }
    public DbSet<ProviderSettings> ProviderSettings { get; set; }
    public DbSet<ExternalDownload> ExternalDownloads { get; set; }
    public DbSet<MetadataProviderSettings> MetadataProviderSettings { get; set; }
    public DbSet<ImportRun> ImportRuns { get; set; }
    public DbSet<ImportCandidate> ImportCandidates { get; set; }
    public DbSet<ImportRunError> ImportRunErrors { get; set; }
    public DbSet<DroppedContent> DroppedContent { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.ApplyJsonColumns();

        builder.Entity<Preferences>()
            #pragma warning disable CS0618
            .PrimitiveCollection(p => p.ConvertToGenreList)
            #pragma warning restore CS0618
            .HasDefaultValue(new List<string>());
        builder.Entity<Preferences>()
            .PrimitiveCollection(p => p.BlackListedTags)
            .HasDefaultValue(new List<string>());
        builder.Entity<Preferences>()
            .PrimitiveCollection(p => p.WhiteListedTags)
            .HasDefaultValue(new List<string>());
        builder.Entity<Preferences>()
            .ComplexCollection(p => p.AgeRatingMappings, b => b.ToJson());
        builder.Entity<Preferences>()
            #pragma warning disable CS0618
            .ComplexCollection(p => p.TagMappings, b => b.ToJson());
            #pragma warning restore CS0618
        builder.Entity<Preferences>()
            .ComplexCollection(p => p.MetadataFieldMappings, b => b.ToJson());
        builder.Entity<Preferences>()
            .ComplexCollection(p => p.LinkFilters, b => b.ToJson());
        builder.Entity<Preferences>()
            .Property(p => p.BookFileFormat)
            .HasDefaultValue(INamingService.DefaultBookFormat);
        builder.Entity<Preferences>()
            .Property(p => p.ForceChapterOneCover)
            .HasDefaultValue(true);
        builder.Entity<Preferences>()
            .PrimitiveCollection(p => p.ImageFallbackStyles)
            .HasDefaultValue(Enum.GetValues<ImageFallbackStyle>().ToList());

        builder.Entity<Connection>()
            .PrimitiveCollection(c => c.FollowedEvents)
            .HasDefaultValue(new List<ConnectionEvent>());

        builder.Entity<MonitoredSeries>()
            #pragma warning disable CS0618
            .PrimitiveCollection(m => m.ValidTitles);
            #pragma warning restore CS0618

        builder.Entity<AuthKey>()
            .PrimitiveCollection(k => k.Roles)
            .HasDefaultValue(new List<string>());

        builder.Entity<ImportCandidate>()
            .PrimitiveCollection(p => p.Files)
            .HasDefaultValue(new List<string>());

        builder.Entity<ImportCandidate>()
            .HasOne(x => x.MonitoredSeries)
            .WithMany()
            .HasForeignKey(x => x.MonitoredSeriesId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<ImportCandidate>()
            .HasIndex(x => new { x.ImportRunId, x.ExternalId });

        builder.Entity<ImportRun>()
            .HasOne(x => x.Integration)
            .WithMany()
            .HasForeignKey(x => x.IntegrationId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<ImportRun>()
            .HasMany(x => x.Results)
            .WithOne(x => x.ImportRun)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<ImportRun>()
            .HasMany(x => x.ImportRunErrors)
            .WithOne(x => x.ImportRun)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<DroppedContent>()
            .HasIndex(dc => dc.MonitoredSeriesId);
        builder.Entity<MonitoredSeries>()
            .Navigation(ms => ms.SearchTitles)
            .AutoInclude();

        builder.Entity<AcquiredRelease>()
            .HasOne(r => r.MonitoredSeries)
            .WithMany()
            .HasForeignKey(r => r.MonitoredSeriesId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<AcquiredRelease>()
            .HasOne<ReleaseProfile>()
            .WithMany()
            .HasForeignKey(r => r.ReleaseProfileId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<MonitoredSeries>()
            .HasOne<ReleaseProfile>()
            .WithMany()
            .HasForeignKey(s => s.ReleaseProfileId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<AcquiredRelease>()
            .HasMany(r => r.Files)
            .WithOne(f => f.AcquiredRelease)
            .HasForeignKey(f => f.AcquiredReleaseId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<ChapterPurchase>()
            .HasOne(p => p.MonitoredSeries)
            .WithMany()
            .HasForeignKey(p => p.MonitoredSeriesId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<MonitoredChapter>()
            .HasOne(c => c.AcquiredFile)
            .WithMany()
            .HasForeignKey(c => c.AcquiredFileId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<ExternalDownload>()
            .HasOne(d => d.AcquiredRelease)
            .WithMany()
            .HasForeignKey(d => d.AcquiredReleaseId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.ApplyProtectedColumns(_protector);
    }

    private static void OnEntityTracked(object? sender, EntityTrackedEventArgs e)
    {
        if (e.FromQuery || e.Entry.State != EntityState.Added || e.Entry.Entity is not IEntityDate entity) return;

        entity.LastModifiedUtc = DateTime.UtcNow;

        if (entity.CreatedUtc == DateTime.MinValue)
        {
            entity.CreatedUtc = DateTime.UtcNow;
        }
    }

    private static void OnEntityStateChanged(object? sender, EntityStateChangedEventArgs e)
    {
        if (e.NewState != EntityState.Modified || e.Entry.Entity is not IEntityDate entity) return;

        entity.LastModifiedUtc = DateTime.UtcNow;

        if (entity.CreatedUtc == DateTime.MinValue)
        {
            entity.CreatedUtc = DateTime.UtcNow;
        }
    }

    public async Task<bool> TableExists(string tableName, CancellationToken cancellationToken)
    {
        var query = Database.IsNpgsql()
            ? Database.SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = {tableName}""")
            : Database.SqlQuery<int>($"""SELECT COUNT(*) AS "Value" FROM sqlite_master WHERE type = 'table' AND name = {tableName}""");
        return await query.SingleAsync(cancellationToken: cancellationToken) > 0;
    }
}
