import {ChangeDetectionStrategy, Component, computed, DestroyRef, effect, EventEmitter, inject, OnInit, signal} from '@angular/core';
import {PageLoader, PaginatorComponent} from "@mnema/shared/_component/paginator/paginator.component";
import {FormControl, FormGroup, FormsModule, ReactiveFormsModule, Validators} from "@angular/forms";
import {takeUntilDestroyed, toSignal} from "@angular/core/rxjs-interop";
import {ActivatedRoute, Router} from "@angular/router";
import {debounceTime, distinctUntilChanged, map, of, startWith, switchMap, tap, timer} from "rxjs";
import {EMPTY_PAGE} from "@mnema/_models/paged-list";
import {DefaultModalOptions} from "@mnema/_models/default-modal-options";
import {Provider} from "@mnema/_models/page";
import {FormControlDefinition} from "@mnema/generic-form/form";
import {ModalService} from "@mnema/_services/modal.service";
import {PageService} from "@mnema/_services/page.service";
import {TranslocoDirective} from "@jsverse/transloco";
import {
  MetadataProvider, MetadataProviders,
  MetadataSearchResult,
  MetadataService
} from "@mnema/features/monitored-series/metadata.service";
import {
  EditMonitoredSeriesModalComponent
} from "@mnema/features/monitored-series/_components/edit-monitored-series-modal/edit-monitored-series-modal.component";
import {
  IntegrationWarningComponent,
  WarningSource
} from "@mnema/shared/_component/integration-warning/integration-warning.component";
import {Series} from "@mnema/page/_components/series-info/_types";
import {querySignal} from "@mnema/shared/signals";
import {debounce, disabled, form, FormField, required} from "@angular/forms/signals";
import {SettingSelectComponent} from "@mnema/shared/form/setting-enum-select/setting-select.component";
import {MetadataProviderPipe} from "@mnema/_pipes/metadata-provider.pipe";
import {ContentFormatPipe} from "@mnema/features/monitored-series/pipes/content-format.pipe";
import {CoverDirective} from "@mnema/_directives/cover.directive";
import {
  UploadFilesModalComponent,
  UploadFilesModalOptions
} from "@mnema/features/monitored-series/_components/upload-files-modal/upload-files-modal.component";


@Component({
  selector: 'app-series-search',
  imports: [
    CoverDirective,
    PaginatorComponent,
    FormsModule,
    ReactiveFormsModule,
    TranslocoDirective,
    IntegrationWarningComponent,
    FormField,
    SettingSelectComponent,
    MetadataProviderPipe,
    ContentFormatPipe,
  ],
  templateUrl: './series-search.component.html',
  styleUrl: './series-search.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SeriesSearchComponent implements OnInit {

  private readonly metadataService = inject(MetadataService);
  private readonly modalService = inject(ModalService);
  private readonly pageService = inject(PageService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  metadata = signal<Map<Provider, FormControlDefinition[]>>(new Map());

  searchModel = querySignal({
    query: '',
    provider: MetadataProvider.Mangabaka
  }, this.route, this.router);

  searchForm = form(this.searchModel, path => {
    required(path.query);
    debounce(path.query, 300);
    disabled(path.query, { when: ctx => {
      if (ctx.valueOf(path.provider) === MetadataProvider.Mangabaka && this.mangabakaUnavailable()) {
        return true;
      }

      if (ctx.valueOf(path.provider) === MetadataProvider.Hardcover && this.hardcoverUnavailable()) {
        return true;
      }

        return false;
    }});

    required(path.provider);
  });

  // Re-checked every 10s while Mangabaka is still downloading/indexing, so search unlocks by itself
  private readonly status = toSignal(
    timer(0, 10_000).pipe(switchMap(() => this.metadataService.status())),
  );

  protected readonly mangabakaUnavailable = computed(
    () => this.searchModel().provider === MetadataProvider.Mangabaka && this.status()?.mangabakaReady === false);
  protected readonly hardcoverUnavailable = computed(
    () => this.searchModel().provider === MetadataProvider.Hardcover && this.status()?.hardcoverConfigured === false);

  pageLoader = computed<PageLoader<MetadataSearchResult>>(() => {
    const searchOptions = this.searchModel();

    if (!searchOptions.query) {
      return () => of(EMPTY_PAGE);
    }

    return (pn, pz) => this.metadataService.search(
      searchOptions.provider,
      searchOptions.query,
      pn,
      pz
    );
  });

  pageReloader = new EventEmitter<void>();

  protected readonly showUploadHint = signal(this.route.snapshot.queryParamMap.get('hint') === 'upload');
  ngOnInit(){
    this.pageService.monitoredSeriesMetadata().pipe(
      tap(m => this.metadata.set(m))
    ).subscribe();
  }

  protected coverUrl(series: Series): string | null {
    const url = series.coverUrl ?? series.chapters[0]?.coverUrl;
    return url || null;
  }

  protected openMonitored(series: MetadataSearchResult) {
    this.router.navigateByUrl('/monitored-series-detail/' + series.monitoredSeriesId[0]).catch(console.error);
  }

  upload(series: Series) {
    const [, component] = this.modalService.open(UploadFilesModalComponent, UploadFilesModalOptions);
    component.searchResult.set(series);
    component.provider.set(this.searchModel().provider);
  }

  monitor(series: Series) {
    const validTitles = [series.title];
    if (series.localizedSeries && !validTitles.includes(series.localizedSeries)) {
      validTitles.push(series.localizedSeries);
    }

    const [modal, component] = this.modalService.open(EditMonitoredSeriesModalComponent, DefaultModalOptions);
    component.series.set({
      id: '',
      title: series.title,
      validTitles: validTitles,
      provider: Provider.NYAA,
      baseDir: '',
      contentFormat: 0,
      format: 0,
      titleOverride: '',
      hardcoverId: this.searchModel().provider === MetadataProvider.Hardcover ? series.id : '',
      mangaBakaId: this.searchModel().provider === MetadataProvider.Mangabaka ? series.id : '',
      externalId: '',
      summary: "",
      lastDataRefreshUtc: '',
      chapters: [],
      unMatchedChapters: [],
      metadata: {},
    });

    this.modalService.onClose$(modal).pipe(
      tap(() => this.pageReloader.emit()),
    ).subscribe();
  }


  protected readonly MetadataProvider = MetadataProvider;
  protected readonly WarningSource = WarningSource;
}
