import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  linkedSignal, OnInit,
  signal,
  TemplateRef,
  viewChild
} from '@angular/core';
import {NgClass, NgTemplateOutlet} from "@angular/common";
import {ActivatedRoute, Router} from "@angular/router";
import {toSignal} from "@angular/core/rxjs-interop";
import {
  MonitoredSeriesService
} from "@mnema/features/monitored-series/monitored-series.service";
import {MonitoredChapterStatusPipe} from "@mnema/features/monitored-series/pipes/monitored-chapter-status.pipe";
import {ProviderNamePipe} from "@mnema/_pipes/provider-name.pipe";
import {ContentFormatPipe} from "@mnema/features/monitored-series/pipes/content-format.pipe";
import {FormatPipe} from "@mnema/features/monitored-series/pipes/format.pipe";
import {translate, TranslocoDirective, TranslocoService} from "@jsverse/transloco";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";
import {PublicationStatus} from "@mnema/_models/monitored-series/series";
import {PublicationStatusPipe} from "@mnema/features/monitored-series/pipes/publication-status.pipe";
import {PublicationStatusIconPipe} from "@mnema/features/monitored-series/pipes/publication-status-icon.pipe";
import {ModalService} from "@mnema/_services/modal.service";
import {EMPTY, filter, finalize, map, switchMap, tap} from "rxjs";
import {SeriesInfoComponent} from "@mnema/page/_components/series-info/series-info.component";
import {
  UploadFilesModalComponent,
  UploadFilesModalOptions
} from "@mnema/features/monitored-series/_components/upload-files-modal/upload-files-modal.component";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {
  EditMonitoredSeriesModalComponent
} from "@mnema/features/monitored-series/_components/edit-monitored-series-modal/edit-monitored-series-modal.component";
import {
  MangabakaCollectionModalComponent
} from "@mnema/features/monitored-series/_components/mangabaka-collection-modal/mangabaka-collection-modal.component";
import {ListSelectModalComponent} from "@mnema/shared/_component/list-select-modal/list-select-modal.component";
import {SignalRService} from "@mnema/_services/signal-r.service";
import {SearchInfo} from "@mnema/_models/downloads/Info";
import {ToastService} from "@mnema/_services/toast.service";
import {DownloadModalComponent} from "@mnema/page/_components/download-modal/download-modal.component";
import {FormControlDefinition, FormDefinition} from "@mnema/_models/generic-form/form";
import {MetadataService} from "@mnema/features/monitored-series/metadata.service";
import {SubscriptionExternalUrlPipe} from "@mnema/_pipes/subscription-external-url.pipe";
import {FormService} from "@mnema/_services/form.service";
import {GenericFormModalComponent} from "@mnema/generic-form/generic-form-modal/generic-form-modal.component";
import {NgbDropdown, NgbDropdownItem, NgbDropdownMenu, NgbDropdownToggle, NgbOffcanvas, NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {GenericForm} from "@mnema/generic-form/generic-form";
import {Tracker} from "@mnema/shared/data-structures/tracker";
import {
  ChapterRowComponent
} from "@mnema/features/monitored-series/monitored-series/chapter-row/chapter-row.component";
import {
  VolumeGroupComponent
} from "@mnema/features/monitored-series/monitored-series/volume-group/volume-group.component";
import {VolumeGroup} from "@mnema/_models/monitored-series/volume-group";
import {resolveChapterCoverUrl} from "@mnema/features/monitored-series/monitored-series/chapter-cover";
import {CoverDirective} from "@mnema/_directives/cover.directive";
import {ImageComponent} from "@mnema/shared/_component/image/image.component";
import {
  RenameFilesModalComponent
} from "@mnema/features/monitored-series/_components/rename-files-modal/rename-files-modal.component";
import {
  SetReleaseModalComponent
} from "@mnema/features/monitored-series/_components/set-release-modal/set-release-modal.component";
import {
  AutoSearchModalComponent
} from "@mnema/features/monitored-series/_components/auto-search-modal/auto-search-modal.component";
import {
  ReleaseSearchModalComponent
} from "@mnema/features/monitored-series/_components/release-search-modal/release-search-modal.component";
import {MetadataProvider} from "@mnema/_models/monitored-series/metadata";
import {canSearchForMissing, Cover, FileMetadata, Format, MonitoredChapter, MonitoredChapterStatus, MonitoredChapterStatuses, MonitoredSeries} from "@mnema/_models/monitored-series/monitored-series";
import {isTorrentProvider} from "@mnema/_models/downloads/page";
import {ReleaseProfileService} from "@mnema/_services/release-profile.service";
import {EventType} from "@mnema/_models/common/signalr";
import {localStorageSignal} from "@mnema/shared/signals";
import {UtilityService} from "@mnema/_services/utility.service";
import {Breakpoint} from "@mnema/_models/common/breakpoint";

type SeriesAction = {
  /** Translation key, relative to series.detail */
  label: string;
  icon: string;
  run: () => void;
};

/** Shorter summaries fit in the collapsed height on mobile */
const COLLAPSIBLE_SUMMARY_LENGTH = 100;

@Component({
  selector: 'app-monitored-series',
  standalone: true,
  imports: [
    CoverDirective, ImageComponent, NgClass, NgTemplateOutlet, ProviderNamePipe, ContentFormatPipe, FormatPipe, TranslocoDirective, UtcToLocalTimePipe, SubscriptionExternalUrlPipe, NgbTooltip, NgbDropdown, NgbDropdownToggle, NgbDropdownMenu, NgbDropdownItem, ChapterRowComponent, VolumeGroupComponent, PublicationStatusPipe, PublicationStatusIconPipe],
  templateUrl: './monitored-series.component.html',
  styleUrl: './monitored-series.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MonitoredSeriesComponent implements OnInit {

  private readonly chapterStatusPipe = new MonitoredChapterStatusPipe();

  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly metadataService = inject(MetadataService);
  private readonly releaseProfileService = inject(ReleaseProfileService);
  private readonly transLoco = inject(TranslocoService);
  private readonly modalService = inject(ModalService);
  private readonly signalR = inject(SignalRService);
  private readonly route = inject(ActivatedRoute);
  private readonly toastR = inject(ToastService);
  private readonly router = inject(Router);
  private readonly formService = inject(FormService);
  private readonly offcanvas = inject(NgbOffcanvas);
  private readonly utilityService = inject(UtilityService);

  protected readonly isMobile = computed(() => this.utilityService.breakPoint() <= Breakpoint.Mobile);

  private readonly data = toSignal(this.route.data);

  metadataEditorHeader = viewChild.required<TemplateRef<any>>('metadataEditorHeader');
  coverPreviewTemplate = viewChild.required<TemplateRef<any>>('coverPreview');

  private selectedChapter = signal<MonitoredChapter | null>(null);
  protected selectedFilePath = signal('');

  protected readonly Format = Format;
  protected readonly canSearchForMissing = canSearchForMissing;
  protected readonly PublicationStatus = PublicationStatus;

  protected publicationStatusClass(status: PublicationStatus): string {
    switch (status) {
      case PublicationStatus.Paused:
        return 'chip-warning';
      case PublicationStatus.Cancelled:
        return 'chip-error';
      default:
        return '';
    }
  }

  protected readonly MonitoredChapterStatus = MonitoredChapterStatus;

  protected failedCovers = signal<Set<string>>(new Set());
  protected coverUpdateInProgress = signal(false);
  protected combineInProgress = signal(false);
  protected buyInProgress = signal(false);
  protected readonly selectedChapters = new Tracker<MonitoredChapter, string>(chapter => chapter.id);

  protected series = linkedSignal(() => this.data()!['series'] as MonitoredSeries);
  protected provider = computed(() => this.series().provider);
  private editFileMetadataFormDefinition = signal<FormDefinition | null>(null);
  protected metadataFormDefinition = signal<FormControlDefinition[]>([]);
  protected metadata = computed(() => {
    const m = this.series().metadata;

    if (this.series().hardcoverId) {
      m["hardcover_series_id"] = [this.series().hardcoverId];
    }

    if (this.series().mangaBakaId) {
      m["manga_baka_id"] = [this.series().mangaBakaId]
    }
    if (this.series().mangaBakaCollectionId) {
      m["manga_baka_collection_id"] = [this.series().mangaBakaCollectionId!];
    }

    if (this.series().externalId) {
      m["external_id"] = [this.series().externalId];
    }

    if (this.series().titleOverride) {
      m["title_override"] = [this.series().titleOverride];
    }

    m["format"] = [this.series().format + ''];
    m["contentFormat"] = [this.series().contentFormat + ''];
    m["monitored_series_id"] = [this.series().id];

    if (!!m["ignore_non_matched_volumes"]) {
      m["ignore_non_matched_volumes"] = ["true"];
    }

    return m;
  });
  private directoryName = computed(() => {
    const directoryOverwrite = this.series().metadata['directory_overwrite'];
    if (directoryOverwrite && directoryOverwrite.length > 0) {
      return directoryOverwrite[0];
    }

    return this.series().titleOverride;
  })

  protected missingHardcoverId = computed(() => !this.series().hardcoverId);
  protected missingMangabakaId = computed(() => !this.series().mangaBakaId);

  protected readonly summaryExpanded = signal(false);
  protected readonly canCollapseSummary = computed(() =>
    this.isMobile() && (this.series().summary?.length ?? 0) > COLLAPSIBLE_SUMMARY_LENGTH);

  protected readonly moreActions = computed<SeriesAction[]>(() => {
    const actions: SeriesAction[] = [
      {label: 'import-files', icon: 'fa-upload', run: () => this.importFiles()},
      {label: 'update-file-metadata', icon: 'fa-pencil', run: () => this.updateAllFileMetadata()},
      {label: 'resolved-series', icon: 'fa-eye', run: () => this.showResolvedSeries()},
    ];

    if (isTorrentProvider(this.series().provider)) {
      actions.push(
        {label: 'release-profile', icon: 'fa-star', run: () => this.pickReleaseProfile()},
        {label: 'set-release', icon: 'fa-tag', run: () => this.setRelease()},
      );
    }

    if (this.series().mangaBakaId) {
      actions.push({label: 'pick-collection', icon: 'fa-layer-group', run: () => this.pickCollection()});
    }

    if (this.missingHardcoverId()) {
      actions.push({label: 'link-hardcover', icon: 'fa-link', run: () => this.searchHardcover()});
    }

    if (this.missingMangabakaId()) {
      actions.push({label: 'link-mangabaka', icon: 'fa-link', run: () => this.searchMangabaka()});
    }

    return actions;
  });
  protected readonly deleteAction = () => this.delete();

  protected activeChapterTab = signal<'chapters' | 'volumes' | 'unmatched'>('chapters');
  private chapterTabInitialized = false;

  protected showNotMonitored = localStorageSignal('monitored-series-show-not-monitored-chapters', false);
  protected showLocked = localStorageSignal('monitored-series-show-locked-chapters', true);
  protected readonly hasLocked = computed(() =>
    this.series().chapters.some(chapter => chapter.status === MonitoredChapterStatus.Locked));

  protected readonly visibleChapters = computed(() => {
    const showNotMonitored = this.showNotMonitored();
    const showLocked = this.showLocked();

    return this.series().chapters.filter(chapter =>
      (showNotMonitored || chapter.status !== MonitoredChapterStatus.NotMonitored)
      && (showLocked || chapter.status !== MonitoredChapterStatus.Locked));
  });

  protected readonly volumeGroups = computed<VolumeGroup[]>(() => {
    const series = this.series();
    const failedCoverIds = this.failedCovers();
    const groups = new Map<string, MonitoredChapter[]>();

    for (const chapter of this.visibleChapters()) {
      const key = this.normalizeVolume(chapter.volume);
      const group = groups.get(key);

      if (group) {
        group.push(chapter);
      } else {
        groups.set(key, [chapter]);
      }
    }

    return [...groups.entries()]
      .map(([key, chapters]) => this.buildVolumeGroup(key, chapters, series, failedCoverIds))
      .sort((first, second) => this.compareVolumeGroups(first, second));
  });


  constructor() {
    this.signalR.events$.pipe(
      filter(e => e.type === EventType.MetadataRefreshed),
      map(e => e.data.seriesId as string),
      filter(id => id === this.series().id),
      switchMap(() => this.monitoredSeriesService.get(this.series().id)),
      tap(series => this.series.set(series))
    ).subscribe();

    effect(() => {
      this.formService.getDownloadMetadata(this.provider()).pipe(
        tap(m => this.metadataFormDefinition.set(m))
      ).subscribe();
    });

    effect(() => {
      const s = this.series();
      if (s && !this.chapterTabInitialized) {
        this.chapterTabInitialized = true;
        if (s.chapters.length === 0 && s.unMatchedChapters.length > 0) {
          this.activeChapterTab.set('unmatched');
        }
      }
    });
  }

  ngOnInit() {
    this.formService.getEditFileMetadataForm().pipe(
      tap(f => this.editFileMetadataFormDefinition.set(f))
    ).subscribe();

    if (!this.volumeGroups().some(g => g.key === '') && this.volumeGroups().some(g => g.chapters.length > 1)) {
      this.activeChapterTab.set('volumes');
    }
  }

  protected openActionSheet(sheet: TemplateRef<unknown>) {
    this.offcanvas.open(sheet, {position: 'bottom', panelClass: 'nav-sheet', ariaLabelledBy: 'series-actions-title'});
  }

  protected closeActionSheet() {
    this.offcanvas.dismiss();
  }

  protected runFromSheet(run: () => void) {
    this.closeActionSheet();
    run();
  }

  setChapterStatus(chapterId: string) {
    const [modal, component] = this.modalService.open(ListSelectModalComponent, {
      size: "lg", centered: true
    });

    component.title.set(this.transLoco.translate('series.detail.select-status'));
    component.inputItems.set(MonitoredChapterStatuses.map(s =>
      ({value: s, label: this.chapterStatusPipe.transform(s)})));
    component.requireConfirmation.set(true);

    this.modalService.onClose$<MonitoredChapterStatus>(modal).pipe(
      switchMap(status => this.monitoredSeriesService.setChapterStatus(this.series().id, chapterId, status)),
      switchMap(() => this.monitoredSeriesService.get(this.series().id)),
      tap(series => this.series.set(series)),
    ).subscribe();
  }

  protected buyChapter(chapter: MonitoredChapter) {
    const price = chapter.price;
    if (price == null || this.buyInProgress()) return;

    this.modalService.confirm$({
      question: this.transLoco.translate('series.detail.confirm-buy', {
        title: chapter.title,
        amount: price.toLocaleString(),
      }),
    }, true).pipe(
      tap(() => this.buyInProgress.set(true)),
      switchMap(() => this.monitoredSeriesService.buyChapter(this.series().id, chapter.id, price)),
      tap(() => this.toastR.successLoco('series.detail.bought', {title: chapter.title})),
      switchMap(() => this.monitoredSeriesService.get(this.series().id)),
      tap(series => this.series.set(series)),
      finalize(() => this.buyInProgress.set(false)),
    ).subscribe();
  }

  protected chapterCoverUrl(chapter: MonitoredChapter): string | null {
    return resolveChapterCoverUrl(this.monitoredSeriesService, this.series(), chapter, this.failedCovers());
  }

  protected toggleNotMonitored(event: Event): void {
    const show = (event.target as HTMLInputElement).checked;
    this.showNotMonitored.set(show);

    if (!show) {
      this.selectedChapters.removeAll(
        this.series().chapters.filter(chapter => chapter.status === MonitoredChapterStatus.NotMonitored));
    }
  }

  protected onCoverError(chapterId: string) {
    this.failedCovers.update(failed => {
      if (failed.has(chapterId)) return failed;

      const next = new Set(failed);
      next.add(chapterId);
      return next;
    });
  }

  protected updateCover(chapter: MonitoredChapter) {
    this.updateCoversFor([chapter]);
  }

  protected updateVolumeCover(group: VolumeGroup) {
    this.updateCoversFor(group.availableChapters);
  }

  protected bulkUpdateCovers() {
    this.updateCoversFor(this.selectedChapters.items());
  }

  private updateCoversFor(chapters: MonitoredChapter[]) {
    if (chapters.length === 0) return;

    const volume = this.normalizeVolume(chapters[0].volume);
    if (chapters.some(chapter => this.normalizeVolume(chapter.volume) !== volume)) {
      this.toastR.errorLoco('series.detail.same-volume-required');
      return;
    }

    if (this.coverUpdateInProgress()) return;

    this.coverUpdateInProgress.set(true);
    this.monitoredSeriesService.covers(this.series().id).pipe(
      switchMap(covers => {
        if (covers.length === 0) {
          this.toastR.warningLoco('series.detail.no-covers');
          return EMPTY;
        }

        const match = covers.find(cover => this.sameVolume(cover.volume, chapters[0].volume));
        if (match) {
          return this.applyCovers(chapters, match);
        }

        return this.pickCover(covers).pipe(
          switchMap(cover => this.applyCovers(chapters, cover)),
        );
      }),
      finalize(() => this.coverUpdateInProgress.set(false)),
    ).subscribe();
  }

  protected combineVolume(group: VolumeGroup) {
    this.combineChaptersFor(group.combineChapters);
  }

  protected combineChapters() {
    this.combineChaptersFor(this.selectedChapters.items());
  }

  private combineChaptersFor(chapters: MonitoredChapter[]) {
    if (chapters.length < 2) {
      this.toastR.errorLoco('series.detail.combine-min-two');
      return;
    }

    const volume = chapters[0].volume;
    if (!volume?.trim()) {
      this.toastR.errorLoco('series.detail.combine-volume-required');
      return;
    }

    const normalizedVolume = this.normalizeVolume(volume);
    if (chapters.some(chapter => this.normalizeVolume(chapter.volume) !== normalizedVolume)) {
      this.toastR.errorLoco('series.detail.combine-same-volume');
      return;
    }

    if (this.combineInProgress()) return;

    this.combineInProgress.set(true);
    this.modalService.confirm$({
      question: this.transLoco.translate('series.detail.confirm-combine', {
        count: chapters.length,
        volume: volume,
      }),
    }, true).pipe(
      switchMap(() => this.monitoredSeriesService.combine(this.series().id, chapters.map(chapter => chapter.id))),
      switchMap(() => this.monitoredSeriesService.get(this.series().id)),
      tap(series => {
        this.series.set(series);
        this.clearChapterSelection();
        this.toastR.successLoco('series.detail.combined');
      }),
      finalize(() => this.combineInProgress.set(false)),
    ).subscribe();
  }

  protected editChapterFile(chapter: MonitoredChapter) {
    if (!chapter.filePath) return;
    this.editFile(chapter.filePath, chapter);
  }

  protected toggleChapter(chapter: MonitoredChapter) {
    this.selectedChapters.toggle(chapter);
  }

  protected isChapterSelected(chapterId: string): boolean {
    return this.selectedChapters.lookup().has(chapterId);
  }

  protected clearChapterSelection() {
    this.selectedChapters.reset();
  }

  private pickCover(covers: Cover[]) {
    const [modal, component] = this.modalService.open(ListSelectModalComponent<Cover>, {
      size: "lg", centered: true
    });

    component.title.set(this.transLoco.translate('series.detail.select-cover'));
    component.inputItems.set(covers.map(cover => ({
      label: cover.volume
        ? this.transLoco.translate('series.detail.volume-label', {volume: cover.volume})
        : this.transLoco.translate('series.detail.no-volume'),
      value: cover,
    })));
    component.itemTemplate.set(this.coverPreviewTemplate());
    component.requireConfirmation.set(true);
    component.isSelectionValidFunc.set(selection => selection.length === 1);

    return this.modalService.onClose$<Cover>(modal, true);
  }

  private applyCovers(chapters: MonitoredChapter[], cover: Cover) {
    return this.monitoredSeriesService.updateCovers(this.series().id, chapters.map(c => c.id), cover.url).pipe(
      switchMap(() => this.monitoredSeriesService.get(this.series().id)),
      tap(series => {
        this.series.set(series);
        this.failedCovers.update(failed => {
          if (chapters.every(c => !failed.has(c.id))) return failed;

          const next = new Set(failed);
          chapters.forEach(c => next.delete(c.id));
          return next;
        });
        this.clearChapterSelection();
        this.toastR.successLoco('series.detail.cover-updated');
      }),
    );
  }

  private sameVolume(first: string, second: string): boolean {
    if (!first?.trim() || !second?.trim()) return false;

    return this.normalizeVolume(first) === this.normalizeVolume(second);
  }

  private normalizeVolume(volume: string): string {
    const parsed = parseFloat(volume);

    return isNaN(parsed) ? (volume ?? '').trim().toLowerCase() : parsed.toString();
  }

  private buildVolumeGroup(
    key: string,
    chapters: MonitoredChapter[],
    series: MonitoredSeries,
    failedCoverIds: ReadonlySet<string>,
  ): VolumeGroup {
    const availableChapters = chapters.filter(chapter =>
      chapter.status === MonitoredChapterStatus.Available && !!chapter.filePath);
    const coverChapter = series.format === Format.Archive
      ? availableChapters.find(chapter => !failedCoverIds.has(chapter.id))
        ?? chapters.find(chapter => !!chapter.coverUrl)
        ?? null
      : chapters.find(chapter => !!chapter.coverUrl) ?? null;

    return {
      key,
      volume: chapters[0]?.volume?.trim() ?? '',
      hasVolume: key.length > 0,
      chapters,
      availableChapters,
      combineChapters: availableChapters.filter(chapter => !!chapter.chapter),
      missingCount: chapters.filter(chapter => chapter.status === MonitoredChapterStatus.Missing).length,
      upcomingCount: chapters.filter(chapter => chapter.status === MonitoredChapterStatus.Upcoming).length,
      lockedCount: chapters.filter(chapter => chapter.status === MonitoredChapterStatus.Locked).length,
      coverChapter,
    };
  }

  private compareVolumeGroups(first: VolumeGroup, second: VolumeGroup): number {
    if (!first.hasVolume) return 1;
    if (!second.hasVolume) return -1;

    const firstNumber = parseFloat(first.volume);
    const secondNumber = parseFloat(second.volume);
    const firstIsNumber = !isNaN(firstNumber);
    const secondIsNumber = !isNaN(secondNumber);

    if (firstIsNumber && secondIsNumber && firstNumber !== secondNumber) {
      return firstNumber - secondNumber;
    }

    if (firstIsNumber !== secondIsNumber) {
      return firstIsNumber ? -1 : 1;
    }

    return first.volume.localeCompare(second.volume);
  }

  refreshMetadata() {
    this.modalService.confirm$({
      question: this.transLoco.translate('series.detail.confirm-refresh-metadata', {name: this.series().title})
    }, true).pipe(
      switchMap(() => this.monitoredSeriesService.refreshMetadata(this.series().id))
    ).subscribe();
  }

  updateAllFileMetadata() {
    this.modalService.confirm$({
      question: this.transLoco.translate('series.detail.confirm-update-file-metadata', {name: this.series().title})
    }, true).pipe(
      switchMap(() => this.monitoredSeriesService.updateAllFileMetadata(this.series().id)),
      tap(result => {
        if (result.errors.length > 0) {
          this.toastR.warningLoco('series.detail.file-metadata-updated-errors',
            {}, {updated: result.updated, errors: result.errors.length});
          return;
        }

        this.toastR.successLoco('series.detail.file-metadata-updated', {}, {updated: result.updated, skipped: result.skipped});
      }),
    ).subscribe();
  }

  renameFiles() {
    const [modal, component] = this.modalService.open(RenameFilesModalComponent, DefaultModalOptions);
    component.series.set(this.series());

    this.modalService.onClose$(modal).pipe(
      switchMap(() => this.monitoredSeriesService.get(this.series().id)),
      tap(series => this.series.set(series)),
    ).subscribe();
  }

  autoSearch() {
    this.monitoredSeriesService.autoSearch(this.series().id).pipe(
      tap(() => this.toastR.infoLoco('series.detail.auto-search-started', {name: this.series().title}))
    ).subscribe();
  }

  autoSearchWithTitles() {
    const [modal, component] = this.modalService.open(AutoSearchModalComponent, {size: 'lg', centered: true});
    component.series.set(this.series());

    this.modalService.onClose$(modal).pipe(
      tap(() => this.toastR.infoLoco('series.detail.auto-search-started', {name: this.series().title}))
    ).subscribe();
  }

  search() {
    this.monitoredSeriesService.search(this.series().id).pipe(
      switchMap(results => {
        if (results.totalCount == 0) {
          this.toastR.warningLoco('series.detail.no-results');
          return EMPTY;
        }

        const [modal, component] = this.modalService.open(ListSelectModalComponent, {
          size: "lg", centered: true
        });
        component.title.set(this.transLoco.translate('series.detail.select-search-result'));
        component.inputItems.set(results.items.map(si => ({label: si.name, value: si, url: si.url, subLabel: si.releaseDate ? new Date(si.releaseDate).toLocaleDateString() : null})));
        component.itemsBeforeVirtual.set(8);
        component.requireConfirmation.set(true);

        return this.modalService.onClose$<SearchInfo>(modal)
      }),
      switchMap(selection => {
        const [modal, component] = this.modalService.open(DownloadModalComponent, {
          size: "xl", centered: true
        });

        component.info.set(selection);
        component.defaultDir.set(this.series().baseDir);
        component.rootDir.set('');
        component.metadataFormDefinition.set(this.metadataFormDefinition());
        component.metadata.set(this.metadata());

        return this.modalService.onClose$(modal);
      }),
      tap(() => this.toastR.infoLoco('series.detail.download-started', {name: this.series().title}))
    ).subscribe();
  }

  searchReleases(titles: string[] = []) {
    const [_, component] = this.modalService.open(ReleaseSearchModalComponent, DefaultModalOptions);
    component.series.set(this.series());
    component.titles.set(titles);
  }

  searchReleasesWithTitles() {
    const [modal, component] = this.modalService.open(AutoSearchModalComponent, {size: 'lg', centered: true});
    component.series.set(this.series());
    component.pickOnly.set(true);

    this.modalService.onClose$<string[]>(modal).pipe(
      tap(titles => this.searchReleases(titles))
    ).subscribe();
  }

  download() {
    const [_, component] = this.modalService.open(DownloadModalComponent, {
      size: "xl", centered: true
    });

    component.info.set({
      id: this.series().externalId,
      downloadUrl: "",
      name: this.series().title,
      description: "",
      size: "",
      tags: [],
      imageUrl: this.series().coverUrl ?? '',
      url: this.series().refUrl ?? '',
      provider: this.series().provider,
    });
    component.defaultDir.set(this.series().baseDir);
    component.rootDir.set('');
    component.metadataFormDefinition.set(this.metadataFormDefinition());
    component.metadata.set(this.metadata());
  }

  showResolvedSeries() {
    this.monitoredSeriesService.resolvedSeries(this.series().id).pipe(
      tap(series => {
        const [_, component] = this.modalService.open(SeriesInfoComponent, DefaultModalOptions)
        component.series.set(series);
      })
    ).subscribe();
  }

  importFiles() {
    const [, component] = this.modalService.open(UploadFilesModalComponent, UploadFilesModalOptions);
    component.monitoredSeries.set(this.series());
  }

  edit() {
    const [modal, component] = this.modalService.open(EditMonitoredSeriesModalComponent, DefaultModalOptions);
    component.series.set(this.series());

    this.modalService.onClose$(modal)
      .pipe(
        switchMap(() => this.monitoredSeriesService.get(this.series().id)),
        tap(series => this.series.set(series)),
      ).subscribe();
  }

  delete() {
    this.modalService.confirm$({
      question: this.transLoco.translate('series.detail.confirm-delete', {name: this.series().title})
    }, true).pipe(
      switchMap(() => this.monitoredSeriesService.delete(this.series().id)),
      tap(() => {
        this.toastR.errorLoco('series.detail.deleted', {name: this.series().title});
        this.router.navigateByUrl('monitored-series').catch(console.error);
      }),
    ).subscribe();
  }

  protected searchHardcover() {
    let title = this.series().titleOverride;
    if (!title) {
      title = this.series().title;
    }

    this.metadataService.pickSeries(MetadataProvider.Hardcover, title).pipe(
      switchMap(id => {
        const series = {...this.series()};
        series.hardcoverId = id;
        return this.monitoredSeriesService.update(series).pipe(
          switchMap(() => this.monitoredSeriesService.get(series.id)),
        );
      }),
      tap(mSeries => this.series.set(mSeries)),
    ).subscribe();
  }

  protected searchMangabaka() {
    let title = this.series().titleOverride;
    if (!title) {
      title = this.series().title;
    }

    this.metadataService.pickSeries(MetadataProvider.Mangabaka, title).pipe(
      switchMap(id => {
        const series = {...this.series()};
        series.mangaBakaId = id;
        return this.monitoredSeriesService.update(series).pipe(
          switchMap(() => this.monitoredSeriesService.get(series.id)),
        );
      }),
      tap(mSeries => this.series.set(mSeries)),
    ).subscribe();
  }

  protected pickReleaseProfile() {
    this.releaseProfileService.getProfiles().pipe(
      switchMap(profiles => {
        const [modal, component] = this.modalService.open(ListSelectModalComponent<string | null>, {
          size: "lg", centered: true
        });

        component.title.set(this.transLoco.translate('series.detail.select-release-profile'));
        component.inputItems.set([
          {
            value: null,
            label: this.transLoco.translate('series.detail.default-release-profile'),
            subLabel: profiles.find(p => p.isDefault)?.name,
          },
          ...profiles.map(p => ({value: p.id, label: p.name})),
        ]);
        component.preSelectedItems.set([this.series().releaseProfileId ?? null]);
        component.requireConfirmation.set(true);

        return this.modalService.onClose$<string | null>(modal, false);
      }),
      switchMap(profileId => this.monitoredSeriesService.setReleaseProfile(this.series().id, profileId).pipe(
        tap(() => {
          this.series.update(series => ({...series, releaseProfileId: profileId}));
          this.toastR.successLoco('series.detail.release-profile-saved', {}, {name: this.series().title});
        }),
      )),
    ).subscribe();
  }

  protected setRelease() {
    const [modal, component] = this.modalService.open(SetReleaseModalComponent, {
      ...DefaultModalOptions,
      ariaLabelledBy: 'set-release-title',
    });
    component.series.set(this.series());

    this.modalService.onClose$(modal).pipe(
      switchMap(() => this.monitoredSeriesService.get(this.series().id)),
      tap(series => this.series.set(series)),
    ).subscribe();
  }

  protected pickCollection() {
    const [modal, component] = this.modalService.open(MangabakaCollectionModalComponent, DefaultModalOptions);

    component.series.set(this.series());

    this.modalService.onClose$(modal).pipe(
      switchMap(s => this.monitoredSeriesService.get((s as MonitoredSeries).id)),
      tap(mSeries => this.series.set(mSeries)),
    ).subscribe();
  }

  protected openBaseDir() {
    const directory = this.directoryName();
    if (!directory) return;

    this.modalService.getDirectory$(this.series().baseDir + '/' + directory, {
      showFiles: true, copy: false, filter: true, create: false
    }).subscribe();
  }

  protected editFile(path: string, chapter: MonitoredChapter | null = null) {
    if (!path) return;

    const form = this.editFileMetadataFormDefinition();
    if (!form) return;

    this.selectedChapter.set(chapter);
    this.selectedFilePath.set(path);

    this.monitoredSeriesService.getFileInfo(this.series().id, path).pipe(
      switchMap((fileInfo) => {
        const [modal, component] = this.modalService.open(GenericFormModalComponent, {
          ...DefaultModalOptions,
          backdrop: 'static',
        });

        let title = translate(form.key + '.modal-title', {seriesName: this.series().title});
        if (fileInfo.volume) {
          title += ` Vol. ${fileInfo.volume}`;
        }
        if (fileInfo.chapter) {
          title += ` Ch. ${fileInfo.chapter}`;
        }
        component.title.set(title);
        component.translationKey.set(form.key);
        component.formDefinition.set(form);
        component.double.set(true);
        component.showChanges.set(true);
        component.initialValue.set(fileInfo.metadata ?? {});
        component.descriptionTemplate.set(this.metadataEditorHeader());

        return this.modalService.onClose$<FileMetadata>(modal);
      }),
      switchMap(f => this.monitoredSeriesService.writeFileMetadata(this.series().id, path, f)),
      tap(() => {
        this.toastR.successLoco('series.edit-file-metadata.metadata-updated', {}, {path: path});
        this.selectedChapter.set(null);
      }),
    ).subscribe();
  }

  protected loadUpstreamMetadata(form: GenericForm<FileMetadata>) {
    this.monitoredSeriesService.getChapterMetadata(this.series().id, this.selectedChapter()?.id).pipe(
      tap(metadata => form.load(metadata)),
    ).subscribe();
  }

}
