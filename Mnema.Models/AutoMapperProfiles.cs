using System.Linq;
using AutoMapper;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.Scanner;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Authentication;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Models;

public class AutoMapperProfiles : Profile
{
    public AutoMapperProfiles()
    {
        #pragma warning disable CS0618
        CreateMap<Subscription, SubscriptionDto>();
        #pragma warning restore CS0618
        CreateMap<Page, PageDto>();
        CreateMap<Notification, NotificationDto>();
        CreateMap<Preferences, PreferencesDto>();
        CreateMap<Connection, ConnectionDto>();
        CreateMap<AcquiredFile, AcquiredFileDto>();
        CreateMap<AcquiredRelease, AcquiredReleaseDto>()
            .ForMember(dest => dest.SeriesTitle, opt
                => opt.MapFrom(src => src.MonitoredSeries == null ? null : src.MonitoredSeries.Title))
            .ForMember(dest => dest.Files, opt
                => opt.MapFrom(src => src.Files.OrderBy(f => f.SourcePath)));
        CreateMap<ChapterPurchase, ChapterPurchaseDto>();
        CreateMap<ReleaseProfile, ReleaseProfileDto>();
        CreateMap<Integration, IntegrationDto>();
        CreateMap<MonitoredSeries, MonitoredSeriesSlimDto>();
        CreateMap<MonitoredChapter, MonitoredChapterSlimDto>()
            .ForMember(dest => dest.VolumeMarker, opt => opt.MapFrom(src => src.Volume))
            .ForMember(dest => dest.ChapterMarker, opt => opt.MapFrom(src => src.Chapter))
            .ForMember(dest => dest.CurrentFile, opt => opt.MapFrom(src =>
                src.AcquiredFile == null
                || src.AcquiredFile.State != AcquiredFileState.Imported
                || !ProviderExtensions.TorrentProviders.Contains(src.AcquiredFile.AcquiredRelease.Provider)
                    ? null
                    : new CurrentFile
                    {
                        FileName = src.AcquiredFile.FileName,
                        ReleaseTitle = src.AcquiredFile.AcquiredRelease.Title,
                        FileSize = src.AcquiredFile.FileSize,
                        VolumeMarker = src.AcquiredFile.VolumeMarker,
                        ChapterMarker = src.AcquiredFile.ChapterMarker,
                    }));
        CreateMap<MonitoredSeries, MonitoredSeriesDto>()
            .ForMember(dest => dest.Chapters, opt
                => opt.MapFrom(src
                    => src.Chapters.OrderBy(c => c.SortOrder)
            ))
            .ForMember(dest => dest.ValidTitles, opt
                => opt.MapFrom(src => src.SearchTitles.Select(t => t.Title)));
        CreateMap<MonitoredSeries, MonitoredSeriesLookupDto>();
        CreateMap<MonitoredSeries, MonitoredSeriesListItemDto>()
            .ForMember(dest => dest.OwnedChapters, opt
                => opt.MapFrom(src => src.Chapters.Count(c => !string.IsNullOrEmpty(c.FilePath))))
            .ForMember(dest => dest.TotalChapters, opt
                => opt.MapFrom(src => src.Chapters.Count(c => c.Status != MonitoredChapterStatus.Locked)))
            .ForMember(dest => dest.NextReleaseDate, opt
                => opt.MapFrom(src => src.Chapters
                    .Where(c => c.Status == MonitoredChapterStatus.Upcoming && c.ReleaseDate != null)
                    .OrderBy(c => c.SortOrder)
                    .Select(c => c.ReleaseDate)
                    .FirstOrDefault()));
        CreateMap<MonitoredChapter, MonitoredChapterDto>()
            .ForMember(dest => dest.SeriesTitle, opt
                => opt.MapFrom(src => src.Series.Title))
            .ForMember(dest => dest.ReleaseTitle, opt => opt.MapFrom(src =>
                src.AcquiredFile == null
                || src.AcquiredFile.State != AcquiredFileState.Imported
                || !ProviderExtensions.TorrentProviders.Contains(src.AcquiredFile.AcquiredRelease.Provider)
                    ? null
                    : src.AcquiredFile.AcquiredRelease.Title));
        CreateMap<MonitoredChapter, MonitoredChapterOptionDto>();
        CreateMap<Cover, CoverDto>();
        CreateMap<AuthKey, AuthKeyDto>();
        CreateMap<MetadataProviderSettings, MetadataProviderSettingsV2Dto>();
        CreateMap<ImportRun, ImportRunDto>();
        CreateMap<ImportCandidate, ImportCandidateDto>();
        CreateMap<ImportRunError, ImportRunErrorDto>();
        CreateMap<ImportRun, ImportRunShallowDto>()
            .ForMember(d => d.ResultCount, o
                => o.MapFrom(s => s.Results.Count))
            .ForMember(d => d.QueuedCount, o
                => o.MapFrom(s => s.Results.Count(d => d.Status == ImportCandidateStatus.Queued)))
            .ForMember(d => d.ImportedCount, o
                => o.MapFrom(s => s.Results.Count(d => d.Status == ImportCandidateStatus.Imported)))
            .ForMember(d => d.RejectedCount, o
                => o.MapFrom(s => s.Results.Count(d => d.Status == ImportCandidateStatus.Rejected)))
            .ForMember(d => d.SkippedCount, o
                => o.MapFrom(s => s.Results.Count(d => d.Status == ImportCandidateStatus.Skipped)))
            .ForMember(d => d.ImportRunErrorCount, o
                => o.MapFrom(s => s.ImportRunErrors.Count));
    }
}
