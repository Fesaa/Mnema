using System.Buffers;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.CompilerServices;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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

internal sealed record MangabakaIndexerSeries(int Id, MangabakaType Type, List<MangabakaTitle> Titles);

public class MangabakaScheduler(
    ILogger<MangabakaScheduler> logger,
    IRecurringJobManagerV2 recurringJobManager,
    HttpClient httpClient,
    ApplicationConfiguration configuration,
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
    private const string DatabaseUrl = "https://api.mangabaka.org/v1/database/series.sqlite.tar.gz";
    public const string DatabaseName = "Mnema.Metadata.Mangabaka.db";
    public const string LuceneIndexName = "Mnema.Metadata.Mangabaka.Lucene";

    public const LuceneVersion Version = LuceneVersion.LUCENE_48;

    /// <summary>
    /// Increment to forcefully rebuild
    /// </summary>
    private const int IndexVersion = 2;

    private static int _busy;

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
        var tempPath = Path.Join(configuration.PersistentStorage, $"{DatabaseName}.tar.gz");

        logger.LogInformation("Downloading database {RemoteUrl} into {DbPath}", DatabaseUrl, dbPath);
        var sw = Stopwatch.StartNew();

        try
        {
            activity.Update("Downloading", DownloadStage);

            using (var response = await httpClient.GetAsync(DatabaseUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                await using var fileStream = File.Create(tempPath);
                await CopyWithProgress(stream, fileStream, response.Content.Headers.ContentLength, activity, ct);
            }

            activity.Update("Extracting", ExtractStage);

            await using (var compressedStream = File.OpenRead(tempPath))
            await using (var gzipStream = new GZipStream(compressedStream, CompressionMode.Decompress))
            await using (var tarReader = new TarReader(gzipStream))
            {
                while (await tarReader.GetNextEntryAsync(false, ct) is { } entry)
                {
                    if (!entry.Name.EndsWith(".db", StringComparison.OrdinalIgnoreCase) &&
                        !entry.Name.EndsWith(".sqlite", StringComparison.OrdinalIgnoreCase)) continue;

                    await entry.ExtractToFileAsync(dbPath, overwrite: true, ct);
                    logger.LogDebug("Database extracted successfully to {DbPath}", dbPath);
                    break;
                }
            }
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }

        logger.LogInformation("Downloaded database {DbPath} in {Elapsed}", dbPath, sw.Elapsed.ToReadableString());

        activity.Update("Creating indexes", SourceIndexStage);
        await EnsureSourceIndexesAsync(ct);
        await ReIndexLucene(activity, SearchIndexStage, ct);
    }

    private static async Task CopyWithProgress(Stream source, Stream destination, long? totalBytes, IActivity activity, CancellationToken ct)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            long copied = 0;
            var lastPercentage = 0;

            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), ct);
                copied += read;

                if (totalBytes is not > 0) continue;

                var percentage = (int)(copied * 100 / totalBytes.Value);
                if (percentage == lastPercentage) continue;

                lastPercentage = percentage;
                activity.Update(stageProgress: percentage / 100f);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async Task EnsureSourceIndexesAsync(CancellationToken cancellationToken)
    {
        logger.LogDebug("Creating source ID indexes on series table");
        var dbPath = Path.Join(configuration.PersistentStorage, DatabaseName);
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}");
        await connection.OpenAsync(cancellationToken);

        string[] indexes =
        [
            "CREATE INDEX IF NOT EXISTS idx_series_source_anilist_id ON series (source_anilist_id);",
            "CREATE INDEX IF NOT EXISTS idx_series_source_my_anime_list_id ON series (source_my_anime_list_id);"
        ];

        foreach (var sql in indexes)
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        logger.LogDebug("Source ID indexes ready");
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
                .AsNoTracking()
                .Where(s => s.MergedWith == null)
                .Select(s => new { s.Id, s.Type, s.Titles})
                .OrderBy(s => s.Id)
                .Where(s => s.Id > seekId)
                .Take(batchSize)
                .ToListAsync(cancellationToken: ct);

            if (items.Count == 0)
                yield break;

            foreach (var series in items)
                yield return new MangabakaIndexerSeries(
                    series.Id,
                    series.Type,
                    series.Titles ?? []
                    );

            currentCursor = items[^1].Id;
            hasMore = items.Count >= batchSize;
        }
    }
}
