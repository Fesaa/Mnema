using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mnema.Common.Extensions;

namespace Mnema.Metadata.Mangabaka;

/// <summary>
/// Read only access to the Mangabaka V2 database dump
/// </summary>
internal class MangabakaDbContext(DbContextOptions<MangabakaDbContext> options): DbContext(options)
{

    public DbSet<MangabakaSeries> Series { get; set; }
    public DbSet<MangabakaSource> Sources { get; set; }
    public DbSet<MangabakaMergedSeries> MergedSeries { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<MangabakaSeries>(series =>
        {
            series.PrimitiveCollection(s => s.Authors);
            series.PrimitiveCollection(s => s.Artists);

            HasEnumMemberConversion(series.Property(s => s.Status));
            HasEnumMemberConversion(series.Property(s => s.Type));
            HasEnumMemberConversion(series.Property(s => s.ContentRating));

            series.HasMany(s => s.Titles).WithOne().HasForeignKey(t => t.SeriesId);
            series.HasMany(s => s.Sources).WithOne().HasForeignKey(s => s.SeriesId);
            series.HasMany(s => s.Tags).WithOne().HasForeignKey(t => t.SeriesId);
            series.HasMany(s => s.Publishers).WithOne().HasForeignKey(p => p.SeriesId);
            series.HasMany(s => s.Links).WithOne().HasForeignKey(l => l.SeriesId);
        });

        modelBuilder.Entity<MangabakaTitle>(title =>
        {
            title.HasKey(t => new { t.SeriesId, t.Position });
            title.PrimitiveCollection(t => t.Traits);
        });

        modelBuilder.Entity<MangabakaSource>()
            .HasKey(s => new { s.SeriesId, s.Provider });

        modelBuilder.Entity<MangabakaSeriesTag>(tag =>
        {
            tag.HasKey(t => new { t.SeriesId, t.TagId });
            HasEnumMemberConversion(tag.Property(t => t.Weight));
            tag.HasOne(t => t.Tag).WithMany().HasForeignKey(t => t.TagId);
        });

        HasEnumMemberConversion(modelBuilder.Entity<MangabakaTag>().Property(t => t.ContentRating));

        modelBuilder.Entity<MangabakaSeriesPublisher>(publisher =>
        {
            publisher.HasKey(p => new { p.SeriesId, p.Position });
            publisher.HasOne(p => p.Publisher).WithMany().HasForeignKey(p => p.PublisherId);
        });

        modelBuilder.Entity<MangabakaLink>()
            .HasKey(l => new { l.SeriesId, l.Id });
    }

    private static void HasEnumMemberConversion<T>(PropertyBuilder<T> property) where T : struct, Enum
    {
        property.HasConversion(v => v.GetEnumMemberValue(), v => v.ParseEnumMemberValue<T>());
    }
}

internal static class MangabakaQueryExtensions
{
    /// <summary>
    /// Loads everything needed to convert a series into metadata, in the order Mangabaka keeps it
    /// </summary>
    public static IQueryable<MangabakaSeries> WithMetadata(this IQueryable<MangabakaSeries> query)
    {
        return query
            .Include(s => s.Titles.OrderBy(t => t.Position))
            .Include(s => s.Sources)
            .Include(s => s.Tags.OrderBy(t => t.Position)).ThenInclude(t => t.Tag)
            .Include(s => s.Publishers.OrderBy(p => p.Position)).ThenInclude(p => p.Publisher)
            .Include(s => s.Links.OrderBy(l => l.Position));
    }
}
