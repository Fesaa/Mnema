import {Component, computed, EventEmitter, inject, OnInit, signal} from '@angular/core';
import {NavService} from "@mnema/_services/nav.service";
import {
  MonitoredSeriesService
} from "../monitored-series.service";
import {dropAnimation} from "@mnema/_animations/drop-animation";
import {ReactiveFormsModule} from "@angular/forms";
import {switchMap, tap} from "rxjs";
import {Provider} from "@mnema/_models/downloads/page";
import {
  IntegrationWarningComponent,
  WarningSource
} from "@mnema/shared/_component/integration-warning/integration-warning.component";
import {ActivatedRoute, Router, RouterLink} from "@angular/router";
import {PaginatorComponent} from "@mnema/shared/_component/paginator/paginator.component";
import {TranslocoDirective} from "@jsverse/transloco";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";
import {ProviderNamePipe} from "@mnema/_pipes/provider-name.pipe";
import {localStorageSignal, querySignal} from "@mnema/shared/signals";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {ModalService} from "@mnema/_services/modal.service";
import {TranslocoService} from "@jsverse/transloco";
import {Clipboard} from "@angular/cdk/clipboard";
import {CalendarService} from "@mnema/features/monitored-series/manager/calendar.service";
import {ToastService} from "@mnema/_services/toast.service";
import {debounce, form, FormField} from "@angular/forms/signals";
import {
  EnumAll,
  EnumAllType,
  SettingSelectComponent
} from "@mnema/shared/form/setting-enum-select/setting-select.component";
import {FormatPipe} from "@mnema/features/monitored-series/pipes/format.pipe";
import {PublicationStatusPipe} from "@mnema/features/monitored-series/pipes/publication-status.pipe";
import {PublicationStatusIconPipe} from "@mnema/features/monitored-series/pipes/publication-status-icon.pipe";
import {PublicationStatus} from "@mnema/_models/monitored-series/series";
import {SettingsService} from "@mnema/_services/settings.service";
import {DismissDirective} from "@mnema/_directives/dismiss.directive";

import {CoverDirective} from "@mnema/_directives/cover.directive";
import {Format, Formats, MonitoredChapterStatus, MonitoredSeries} from "@mnema/_models/monitored-series/monitored-series";

type Filter = {
  filterText: string;
  format: Format | EnumAllType;
  provider: Provider | EnumAllType;
  publicationStatus: PublicationStatus | EnumAllType;
}

enum View {
  Table = 0,
  Grid = 1
}

@Component({
  selector: 'app-monitored-series-manager',
  imports: [
    CoverDirective,
    TranslocoDirective,
    ReactiveFormsModule,
    RouterLink,
    PaginatorComponent,
    UtcToLocalTimePipe,
    ProviderNamePipe,
    NgbTooltip,
    IntegrationWarningComponent,
    FormField,
    SettingSelectComponent,
    FormatPipe,
    PublicationStatusPipe,
    PublicationStatusIconPipe,
    DismissDirective,
  ],
  templateUrl: './monitored-series-manager.component.html',
  styleUrl: './monitored-series-manager.component.scss',
  animations: [dropAnimation]
})
export class MonitoredSeriesManagerComponent implements OnInit {

  private readonly navService = inject(NavService);
  protected readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly clipboard = inject(Clipboard);
  private readonly calendarService = inject(CalendarService);
  private readonly toastService = inject(ToastService);
  private readonly modalService = inject(ModalService);
  private readonly transLoco = inject(TranslocoService);
  protected readonly settingsService = inject(SettingsService);

  hasAny = signal(false);
  anyWithoutExternalId = signal(false);
  hasHost = signal(true);
  providers = signal<Provider[]>([]);

  viewModel = localStorageSignal<View>('monitored-series-view', View.Grid);

  filterQuery = querySignal<Filter>({
    filterText: '',
    format: EnumAll,
    provider: EnumAll,
    publicationStatus: EnumAll,
  }, this.route, this.router);

  filterForm = form(this.filterQuery, path => {
    debounce(path.filterText, 400);
  });

  protected readonly isFiltered = computed(() => {
    const query = this.filterQuery();
    return !!query.filterText || (query.provider !== null && query.provider !== undefined);
  });

  pageLoader = computed(() => {
    const query = this.filterQuery();
    return (pn: number, ps: number) =>
      this.monitoredSeriesService.all({
        query: query.filterText,
        provider: query.provider === EnumAll ? null : query.provider,
        format: query.format === EnumAll ? null : query.format,
        publicationStatus: query.publicationStatus === EnumAll ? null : query.publicationStatus,
      }, pn, ps);
  });
  pageReloader = new EventEmitter<void>();

  protected readonly EnumAll = EnumAll;

  /**
   * Goes to the next filter: all, then ongoing, then completed, and back to all
   */
  protected cyclePublicationStatus() {
    const current = this.filterQuery().publicationStatus;
    const next = current === PublicationStatus.Ongoing
      ? PublicationStatus.Completed
      : current === PublicationStatus.Completed
        ? EnumAll
        : PublicationStatus.Ongoing;

    this.filterForm.publicationStatus().value.set(next);
  }

  ngOnInit(): void {
    this.monitoredSeriesService.anyWithoutExternalId().subscribe(v => this.anyWithoutExternalId.set(v));
    this.navService.setNavVisibility(true);
    this.monitoredSeriesService.getInUseProviders().subscribe(p => this.providers.set(p));
    this.settingsService.isHostSetup().subscribe(s => this.hasHost.set(s));
  }

  nextReleaseDate(series: MonitoredSeries) {
    const upcomingWithReleaseDate = series.chapters
      .filter(c => c.status === MonitoredChapterStatus.Upcoming)
      .filter(c => c.releaseDate !== null);

    if (upcomingWithReleaseDate.length > 0) {
      return upcomingWithReleaseDate[0].releaseDate;
    }

    return null;
  }

  delete(series: MonitoredSeries) {
    this.modalService.confirm$({
      question: this.transLoco.translate('series.list.confirm-delete', {title: series.title})
    }, true).pipe(
      switchMap(() => this.monitoredSeriesService.delete(series.id)),
      tap(() => {
        this.toastService.successLoco('series.list.toasts.delete.success', {name: series.title});
        this.pageReloader.emit();
      }),
    ).subscribe();
  }

  totalChapters(series: MonitoredSeries) {
    return series.chapters?.filter(c => c.status !== MonitoredChapterStatus.Locked).length ?? 0;
  }

  ownedChapters(series: MonitoredSeries) {
    return series.chapters.filter(c => !!c.filePath).length;
  }

  copyCalendarLink() {
    this.calendarService.getCalenderLink().pipe(
      tap(url => this.clipboard.copy(url)),
      tap(() => {
        this.toastService.successLoco('series.list.calendar.link-copied');
      }),
    ).subscribe();
  }

  protected readonly WarningSource = WarningSource;
  protected readonly View = View;
  protected readonly Formats = Formats;
  protected readonly PublicationStatus = PublicationStatus;
}
