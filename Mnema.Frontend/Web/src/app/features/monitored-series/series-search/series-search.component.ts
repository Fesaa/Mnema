import {ChangeDetectionStrategy, Component, computed, DestroyRef, effect, EventEmitter, inject, OnInit, signal} from '@angular/core';
import {PageLoader, PaginatorComponent} from "@mnema/shared/_component/paginator/paginator.component";
import {FormControl, FormGroup, FormsModule, ReactiveFormsModule, Validators} from "@angular/forms";
import {takeUntilDestroyed, toSignal} from "@angular/core/rxjs-interop";
import {ActivatedRoute, Router} from "@angular/router";
import {debounceTime, distinctUntilChanged, EMPTY, map, of, startWith, switchMap, tap, timer} from "rxjs";
import {EMPTY_PAGE} from "@mnema/_models/paged-list";
import {DefaultModalOptions} from "@mnema/_models/default-modal-options";
import {Provider} from "@mnema/_models/page";
import {FormControlDefinition} from "@mnema/generic-form/form";
import {ModalService} from "@mnema/_services/modal.service";
import {PageService} from "@mnema/_services/page.service";
import {TranslocoDirective, TranslocoService} from "@jsverse/transloco";
import {
  MetadataKind,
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
import {PersonRole, PublicationStatus, Series} from "@mnema/page/_components/series-info/_types";
import {querySignal} from "@mnema/shared/signals";
import {debounce, disabled, form, FormField, required} from "@angular/forms/signals";
import {MetadataProviderPipe} from "@mnema/_pipes/metadata-provider.pipe";
import {ContentFormatPipe} from "@mnema/features/monitored-series/pipes/content-format.pipe";
import {CoverDirective} from "@mnema/_directives/cover.directive";
import {
  UploadFilesModalComponent,
  UploadFilesModalOptions
} from "@mnema/features/monitored-series/_components/upload-files-modal/upload-files-modal.component";

import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {ContentService} from "@mnema/_services/content.service";
import {ToastService} from "@mnema/_services/toast.service";
import {MetadataBag} from "@mnema/_models/search";
import {SearchInfo} from "@mnema/_models/Info";
import {ListSelectModalComponent} from "@mnema/shared/_component/list-select-modal/list-select-modal.component";
import {DownloadModalComponent} from "@mnema/page/_components/download-modal/download-modal.component";
import {ContentFormat, Format} from "@mnema/features/monitored-series/monitored-series.service";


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
    MetadataProviderPipe,
    ContentFormatPipe,
    NgbTooltip,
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
  private readonly contentService = inject(ContentService);
  private readonly toastR = inject(ToastService);
  private readonly transLoco = inject(TranslocoService);

  metadata = signal<Map<Provider, FormControlDefinition[]>>(new Map());

  searchModel = querySignal({
    query: '',
    provider: MetadataProvider.Mangabaka,
    /** Books are only searchable on Hardcover */
    kind: MetadataKind.Series,
  }, this.route, this.router);

  /** The kind actually searched, books only exist on Hardcover */
  protected readonly searchKind = computed(() => this.searchModel().provider === MetadataProvider.Hardcover
    ? this.searchModel().kind
    : MetadataKind.Series);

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

    const kind = this.searchKind();

    return (pn, pz) => this.metadataService.search(
      searchOptions.provider,
      searchOptions.query,
      pn,
      pz,
      kind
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

  /** Comma separated writers, null if there are none */
  protected authors(series: Series): string | null {
    const writers = series.people
      .filter(p => p.roles.includes(PersonRole.Writer))
      .map(p => p.name);

    return writers.length > 0 ? writers.join(', ') : null;
  }

  protected isCompleted(series: Series) {
    return series.status === PublicationStatus.Completed;
  }

  protected isBook(series: MetadataSearchResult) {
    return series.kind === MetadataKind.Book;
  }

  protected readonly searchProviders = [MetadataProvider.Hardcover, MetadataProvider.Mangabaka];

  protected setProvider(provider: MetadataProvider) {
    this.searchModel.update(model => ({...model, provider}));
  }

  protected setKind(kind: MetadataKind) {
    this.searchModel.update(model => ({...model, kind}));
  }

  /** Search Hardcover for the series a book belongs to */
  protected openSeries(series: MetadataSearchResult) {
    if (!series.partOfSeries) return;

    this.searchModel.set({
      query: series.partOfSeries.title,
      provider: MetadataProvider.Hardcover,
      kind: MetadataKind.Series,
    });
  }

  protected openMonitored(series: MetadataSearchResult) {
    this.router.navigateByUrl('/monitored-series-detail/' + series.monitoredSeriesId[0]).catch(console.error);
  }

  upload(series: MetadataSearchResult) {
    const [, component] = this.modalService.open(UploadFilesModalComponent, UploadFilesModalOptions);
    component.searchResult.set(series);
    component.provider.set(this.searchModel().provider);
  }

  searchNyaa(series: MetadataSearchResult) {
    this.contentService.search({provider: Provider.NYAA, query: series.title, modifiers: {}}).pipe(
      switchMap(results => {
        if (results.totalCount === 0) {
          this.toastR.warningLoco('series.detail.no-results');
          return EMPTY;
        }

        const [modal, component] = this.modalService.open(ListSelectModalComponent, {size: 'lg', centered: true});
        component.title.set(this.transLoco.translate('series.detail.select-search-result'));
        component.inputItems.set(results.items.map(si => ({label: si.name, value: si, url: si.url, subLabel: si.releaseDate ? new Date(si.releaseDate).toLocaleDateString() : null})));
        component.itemsBeforeVirtual.set(8);
        component.requireConfirmation.set(true);

        return this.modalService.onClose$<SearchInfo>(modal);
      }),
      switchMap(selection => this.pageService.metadata(Provider.NYAA).pipe(map(form => [selection, form] as const))),
      switchMap(([selection, form]) => {
        const [modal, component] = this.modalService.open(DownloadModalComponent, {size: 'xl', centered: true});

        const contentFormat = series.contentFormat ?? ContentFormat.Manga;
        const format = contentFormat === ContentFormat.Manga || contentFormat === ContentFormat.Comic
          ? Format.Archive : Format.Epub;

        const metadata: MetadataBag = {
          format: [format + ''],
          contentFormat: [contentFormat + ''],
          title_override: [series.title],
        };
        if (this.searchModel().provider === MetadataProvider.Hardcover) {
          metadata[this.isBook(series) ? 'hardcover_book_id' : 'hardcover_series_id'] = [series.id];
        } else {
          metadata['manga_baka_id'] = [series.id];
        }

        component.info.set(selection);
        component.defaultDir.set('');
        component.rootDir.set('');
        component.metadataFormDefinition.set(form);
        component.metadata.set(metadata);

        return this.modalService.onClose$(modal);
      }),
      tap(() => this.toastR.infoLoco('series.detail.download-started', {name: series.title})),
    ).subscribe();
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
  protected readonly MetadataKind = MetadataKind;
  protected readonly WarningSource = WarningSource;
}
