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
        CreateMap<ContentRelease, ContentReleaseDto>();
        CreateMap<Integration, IntegrationDto>();
        CreateMap<MonitoredSeries, MonitoredSeriesDto>()
            .ForMember(dest => dest.Chapters, opt
                => opt.MapFrom(src
                    => src.Chapters.OrderBy(c => c.SortOrder)
            ))
            .ForMember(dest => dest.ValidTitles, opt
                => opt.MapFrom(src => src.SearchTitles.Select(t => t.Title)));
        CreateMap<MonitoredSeries, MonitoredSeriesLookupDto>();
        CreateMap<MonitoredChapter, MonitoredChapterDto>()
            .ForMember(dest => dest.SeriesTitle, opt
                => opt.MapFrom(src => src.Series.Title));
        CreateMap<MonitoredChapter, MonitoredChapterOptionDto>();
        CreateMap<Cover, CoverDto>();
        CreateMap<AuthKey, AuthKeyDto>();
        CreateMap<MetadataProviderSettings, MetadataProviderSettingsV2Dto>();
        CreateMap<ImportScan, ImportScanDto>();
        CreateMap<ImportScanResult, ImportScanResultDto>();
        CreateMap<ImportError, ImportErrorDto>();
        CreateMap<ImportScan, ImportScanShallowDto>()
            .ForMember(d => d.ResultCount, o
                => o.MapFrom(s => s.Results.Count))
            .ForMember(d => d.QueuedCount, o
                => o.MapFrom(s => s.Results.Count(d => d.Status == ImportResultStatus.Queued)))
            .ForMember(d => d.ImportedCount, o
                => o.MapFrom(s => s.Results.Count(d => d.Status == ImportResultStatus.Imported)))
            .ForMember(d => d.RejectedCount, o
                => o.MapFrom(s => s.Results.Count(d => d.Status == ImportResultStatus.Rejected)))
            .ForMember(d => d.SkippedCount, o
                => o.MapFrom(s => s.Results.Count(d => d.Status == ImportResultStatus.Skipped)))
            .ForMember(d => d.ImportErrorCount, o
                => o.MapFrom(s => s.ImportErrors.Count));
    }
}
