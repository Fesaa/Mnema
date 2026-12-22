using System.Buffers;
using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Hangfire;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Cjk;
using Lucene.Net.Analysis.Ja;
using Lucene.Net.Analysis.Miscellaneous;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Documents.Extensions;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Lucene.Net.Util;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Scheduling;
using Mnema.API.Settings;
using Mnema.Common.Extensions;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Directory = System.IO.Directory;

namespace Mnema.Metadata.Mangabaka;

public static class MangabakaFields
{
    public const string Id = "id";
    public const string Type = "type";
    public const string Title = "title";
    public const string JaTitle = "ja_title";
    public const string KoTitle = "ko_title";
    public const string ZhTitle = "zh_title";

    public static readonly string[] TitleFields = [Title, JaTitle, KoTitle, ZhTitle];

    public static Analyzer PerFieldAnalyzer()
    {
        var analyzerMap = new Dictionary<string, Analyzer>
        {
            [Title] = new StandardAnalyzer(MangabakaScheduler.Version),
            [JaTitle] = new JapaneseAnalyzer(MangabakaScheduler.Version),
            [KoTitle] = new CJKAnalyzer(MangabakaScheduler.Version),
            [ZhTitle] = new CJKAnalyzer(MangabakaScheduler.Version)
        };

        return new PerFieldAnalyzerWrapper(new StandardAnalyzer(MangabakaScheduler.Version), analyzerMap);
    }
}

internal sealed record MangabakaIndexerTitle(string Language, string Title);

internal sealed record MangabakaIndexerSeries(int Id, MangabakaType Type, List<MangabakaIndexerTitle> Titles);

public class MangabakaScheduler(
    ILogger<MangabakaScheduler> logger,
    IRecurringJobManagerV2 recurringJobManager,
    HttpClient httpClient,
    ApplicationConfiguration configuration,
    IHostEnvironment environment,
    IServiceScopeFactory scopeFactory,
    ISettingsService settingsService,
    IActivityService activityService
    ): IScheduled
{
    private const int DownloadStage = 1;
    private const int ExtractStage = 2;
    private const int SourceIndexStage = 3;
    private const int SearchIndexStage = 4;

    private static readonly ActivityStages DatabaseStages = ActivityStages.Weighted(45, 15, 10, 30);

    private const string JobId = "metadata.mangabaka";
    private const string CronExpression = "0 1 * * 0";
    private const string DumpBaseUrl = "https://api.mangabaka.org/v2/database/";
    private const string DumpManifestUrl = DumpBaseUrl + "manifest.json";
    public const string DatabaseName = "Mnema.Metadata.Mangabaka.V2.db";
    /// <summary>
    /// Holds the checksum of the dump currently in use
    /// </summary>
    private const string DatabaseVersionName = DatabaseName + ".sha256";
    private const string LegacyDatabaseName = "Mnema.Metadata.Mangabaka.db";
    public const string LuceneIndexName = "Mnema.Metadata.Mangabaka.Lucene";

    public const LuceneVersion Version = LuceneVersion.LUCENE_48;

    /// <summary>
    /// Increment to forcefully rebuild
    /// </summary>
    private const int IndexVersion = 3;

    private static int _busy;

    /// <summary>
    /// Read only, as opening a missing database would otherwise create an empty one and stop it from being downloaded
    /// </summary>
    internal static string ConnectionString(ApplicationConfiguration configuration)
    {
        return new SqliteConnectionStringBuilder
        {
            DataSource = Path.Join(configuration.PersistentStorage, DatabaseName),
            Mode = SqliteOpenMode.ReadOnly,
        }.ToString();
    }

    /// <summary>
    /// True once the database and index exist, and neither is being (re)built.
    /// Searching before this returns nothing useful
    /// </summary>
    public static bool IsReady(ApplicationConfiguration configuration)
    {
        return Volatile.Read(ref _busy) == 0
               && File.Exists(Path.Join(configuration.PersistentStorage, DatabaseName))
               && Directory.Exists(Path.Join(configuration.PersistentStorage, LuceneIndexName));
    }

    private static readonly RecurringJobOptions RecurringJobOptions = new() { TimeZone = TimeZoneInfo.Local };

    public async Task EnsureScheduledAsync(CancellationToken cancellationToken)
    {
        recurringJobManager.AddOrUpdate<MangabakaScheduler>(JobId,
            s => s.DownloadDatabase(CancellationToken.None),
            CronExpression, RecurringJobOptions);

        var dbPath = Path.Join(configuration.PersistentStorage, DatabaseName);
        var indexPath = Path.Join(configuration.PersistentStorage, LuceneIndexName);

        if (!File.Exists(dbPath))
        {
            BackgroundJob.Enqueue(() => DownloadDatabase(CancellationToken.None));
        }
        else if (!Directory.Exists(indexPath) || await settingsService.GetSettingAsync(ServerSettingKeys.LuceneVersion, cancellationToken) < IndexVersion)
        {
            await using var activity = activityService.Start(ActivityCategory.Database, "Rebuilding Mangabaka search index");
            try
            {
                await ReIndexLucene(activity, 1, cancellationToken);
                activity.Success("Search index is up to date");
            }
            catch (Exception ex)
            {
                activity.Failed(ex.Message);
                throw;
            }
        }

        // Correct typo from the past
        if (Directory.Exists("Mnema.Metadata.Langabaka.Lucene"))
        {
            Directory.Delete("Mnema.Metadata.Langabaka.Lucene", true);
        }
    }

    public async Task DownloadDatabase(CancellationToken ct)
    {
        await using var activity = activityService.Start(ActivityCategory.Database, "Updating Mangabaka database", stages: DatabaseStages);

        Interlocked.Increment(ref _busy);
        try
        {
            await DownloadDatabaseCore(activity, ct);
            activity.Success("Database is up to date");
        }
        catch (Exception ex)
        {
            activity.Failed(ex.Message);
            throw;
        }
        finally
        {
            Interlocked.Decrement(ref _busy);
        }
    }

    private async Task DownloadDatabaseCore(IActivity activity, CancellationToken ct)
    {
        var dbPath = Path.Join(configuration.PersistentStorage, DatabaseName);
        var versionPath = Path.Join(configuration.PersistentStorage, DatabaseVersionName);
        var archivePath = $"{dbPath}.zip";
        var stagedPath = $"{dbPath}.staged";

        activity.Update("Downloading", DownloadStage);

        var manifest = await httpClient.GetFromJsonAsync<MangabakaDumpManifest>(DumpManifestUrl, ct);
        var dump = manifest?.FindLatestSupported()
                   ?? throw new InvalidOperationException("Mangabaka does not provide a database dump supported by this version of Mnema");

        if (File.Exists(dbPath) && File.Exists(versionPath) &&
            string.Equals((await File.ReadAllTextAsync(versionPath, ct)).Trim(), dump.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogInformation("Database is already on the newest dump {File}", dump.File);
            return;
        }

        logger.LogInformation("Downloading database {File} into {DbPath}", dump.File, dbPath);
        var sw = Stopwatch.StartNew();

        // The current database stays in place until the new one is complete
        try
        {
            await DownloadDump(dump, archivePath, activity, ct);

            activity.Update("Extracting", ExtractStage);
            await ExtractDatabase(archivePath, stagedPath, ct);

            activity.Update("Creating indexes", SourceIndexStage);
            await PrepareDatabase(stagedPath, ct);

            // Idle pooled connections would keep reading the replaced file
            await using (var connection = new SqliteConnection(ConnectionString(configuration)))
            {
                SqliteConnection.ClearPool(connection);
            }

            File.Move(stagedPath, dbPath, overwrite: true);
        }
        finally
        {
            File.Delete(archivePath);
            File.Delete(stagedPath);
        }

        logger.LogInformation("Downloaded database {DbPath} in {Elapsed}", dbPath, sw.Elapsed.ToReadableString());

        await ReIndexLucene(activity, SearchIndexStage, ct);

        // Only after indexing, so a failure there is retried instead of skipped
        await File.WriteAllTextAsync(versionPath, dump.Sha256, ct);

        RemoveLegacyDatabase();
    }

    private async Task DownloadDump(MangabakaDumpFile dump, string archivePath, IActivity activity, CancellationToken ct)
    {
        using var response = await httpClient.GetAsync(DumpBaseUrl + Uri.EscapeDataString(dump.File), HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        await using var fileStream = File.Create(archivePath);

        var sha256 = await CopyWithProgress(stream, fileStream, dump.Size, activity, ct);
        if (!string.Equals(sha256, dump.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Mangabaka dump {dump.File} has checksum {sha256}, expected {dump.Sha256}");
    }

    private static async Task ExtractDatabase(string archivePath, string destination, CancellationToken ct)
    {
        await using var archive = await ZipFile.OpenReadAsync(archivePath, ct);

        var entry = archive.Entries.FirstOrDefault(e =>
                        e.Name.EndsWith(".db", StringComparison.OrdinalIgnoreCase) ||
                        e.Name.EndsWith(".sqlite", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("The Mangabaka dump does not contain a database");

        await entry.ExtractToFileAsync(destination, overwrite: true, ct);
    }

    /// <summary>
    /// Copies the stream, and returns the SHA-256 of its content
    /// </summary>
    private static async Task<string> CopyWithProgress(Stream source, Stream destination, long totalBytes, IActivity activity, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            long copied = 0;
            var lastPercentage = 0;

            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await destination.WriteAsync(buffer.AsMemory(0, read), ct);
                copied += read;

                var percentage = (int)(copied * 100 / totalBytes);
                if (percentage == lastPercentage) continue;

                lastPercentage = percentage;
                activity.Update(stageProgress: percentage / 100f);
            }

            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Adds the index used to find series by their AniList or MyAnimeList id
    /// </summary>
    private static async Task PrepareDatabase(string dbPath, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False");
        await connection.OpenAsync(cancellationToken);

        await using var cmd = connection.CreateCommand();
        // The dump uses WAL, which needs extra files next to the database even when only reading
        cmd.CommandText = """
                          PRAGMA journal_mode = DELETE;
                          CREATE INDEX IF NOT EXISTS idx_series_sources_provider_id ON series_sources (provider, id);
                          """;
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// The V1 database is several gigabytes, and no longer used
    /// </summary>
    private void RemoveLegacyDatabase()
    {
        // Other branches may still need it
        if (environment.IsDevelopment()) return;

        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            var path = Path.Join(configuration.PersistentStorage, LegacyDatabaseName + suffix);
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Failed to remove the old Mangabaka database {Path}", path);
            }
        }
    }

    private async Task ReIndexLucene(IActivity activity, int stage, CancellationToken ct)
    {
        Interlocked.Increment(ref _busy);
        try
        {
            await ReIndexLuceneCore(activity, stage, ct);
        }
        finally
        {
            Interlocked.Decrement(ref _busy);
        }
    }

    private async Task ReIndexLuceneCore(IActivity activity, int stage, CancellationToken ct)
    {
        logger.LogDebug("Reindexing {Index}", LuceneIndexName);
        var sw = Stopwatch.StartNew();

        using var scope = scopeFactory.CreateScope();

        var searchManager = scope.ServiceProvider.GetRequiredKeyedService<SearcherManager>(MetadataProvider.Mangabaka);
        var indexPath = scope.ServiceProvider.GetRequiredKeyedService<FSDirectory>(MetadataProvider.Mangabaka);
        var ctx = scope.ServiceProvider.GetRequiredService<MangabakaDbContext>();

        var writerConfig = new IndexWriterConfig(Version, MangabakaFields.PerFieldAnalyzer());
        using var writer = new IndexWriter(indexPath, writerConfig);

        writer.DeleteAll();

        activity.Update("Building search index", stage);

        var lastId = await ctx.Series.MaxAsync(s => (int?)s.Id, ct) ?? 0;
        var indexed = 0;

        await foreach (var series in BatchedSeries(ctx, ct: ct)
                           .Where(s => s.Titles.Count > 0)
                           .WithCancellation(ct))
        {
            var document = new Document
            {
                new StringField(MangabakaFields.Id, series.Id.ToString(), Field.Store.YES),
                new StringField(MangabakaFields.Type, series.Type.GetEnumMemberValue(), Field.Store.NO),
            };

            foreach (var title in series.Titles)
            {
                var field = title.Language switch
                {
                    "ja" => MangabakaFields.JaTitle,
                    "ko" => MangabakaFields.KoTitle,
                    "zh" or "zh-hk" => MangabakaFields.ZhTitle,
                    _ => MangabakaFields.Title
                };

                document.AddTextField(field, title.Title, Field.Store.YES);
            }

            writer.AddDocument(document);

            if (++indexed % 1000 == 0)
                activity.Update(stageProgress: (float)series.Id / lastId);
        }

        writer.Commit();

        searchManager.MaybeRefresh();

        await settingsService.SetSettingAsync(ServerSettingKeys.LuceneVersion, IndexVersion, ct);

        logger.LogInformation("Reindexed {Index} in {Elapsed}", LuceneIndexName, sw.Elapsed.ToReadableString());
    }

    private static async IAsyncEnumerable<MangabakaIndexerSeries> BatchedSeries(MangabakaDbContext ctx,
        int batchSize = 1000,
        [EnumeratorCancellation] CancellationToken ct = default)
    {

        var currentCursor = 0;
        var hasMore = true;

        while (hasMore)
        {
            var seekId = currentCursor;

            var items = await ctx.Series
                .Where(s => s.Id > seekId)
                .OrderBy(s => s.Id)
                .Take(batchSize)
                .Select(s => new MangabakaIndexerSeries(
                    s.Id,
                    s.Type,
                    s.Titles
                        .OrderBy(t => t.Position)
                        .Select(t => new MangabakaIndexerTitle(t.Language, t.Title))
                        .ToList()))
                .ToListAsync(cancellationToken: ct);

            if (items.Count == 0)
                yield break;

            foreach (var series in items)
                yield return series;

            currentCursor = items[^1].Id;
            hasMore = items.Count >= batchSize;
        }
    }
}
