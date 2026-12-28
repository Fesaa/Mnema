import {ChangeDetectionStrategy, Component, computed, DestroyRef, inject, model, OnInit, signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbActiveModal} from '@ng-bootstrap/ng-bootstrap';
import {catchError, EMPTY, finalize, tap} from 'rxjs';
import {MonitoredSeriesService} from '@mnema/features/monitored-series/monitored-series.service';
import {MonitoredSeries} from '@mnema/_models/monitored-series/monitored-series';
import {DownloadRelease, FeedRelease, ReleaseFile} from '@mnema/_models/monitored-series/release';
import {ToastService} from '@mnema/_services/toast.service';
import {FileSizePipe} from '@mnema/_pipes/file-size.pipe';
import {UtcToLocalTimePipe} from '@mnema/_pipes/utc-to-local.pipe';
import {LoadingSpinnerComponent} from '@mnema/shared/_component/loading-spinner/loading-spinner.component';
import {Tracker} from '@mnema/shared/data-structures/tracker';

type FileRow = ReleaseFile & {
  id: string;
  release: FeedRelease;
}

@Component({
  selector: 'app-release-search-modal',
  imports: [TranslocoDirective, FileSizePipe, UtcToLocalTimePipe, LoadingSpinnerComponent],
  templateUrl: './release-search-modal.component.html',
  styleUrl: './release-search-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ReleaseSearchModalComponent implements OnInit {

  private readonly modal = inject(NgbActiveModal);
  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly toastService = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  series = model.required<MonitoredSeries>();
  titles = model<string[]>([]);

  protected readonly searching = signal(true);
  protected readonly searchFailed = signal(false);
  protected readonly downloading = signal(false);
  protected readonly failedReleases = signal(0);
  protected readonly hasMore = signal(false);
  protected readonly loadingMore = signal(false);

  protected readonly files = signal<FileRow[]>([]);
  protected readonly selected = new Tracker<FileRow, string>(file => file.id);

  // Grouped downloads are told apart by their external metadata
  private readonly canUseGrouped = computed(() => !!this.series().hardcoverId || !!this.series().mangaBakaId);
  protected readonly missingMetadata = computed(() =>
    !this.canUseGrouped() && this.files().some(file => file.release.isGroupedRelease));
  protected readonly recommended = computed(() => this.findRecommended(this.files().filter(file => this.canSelect(file))));
  protected readonly recommendedIds = computed(() => new Set(this.recommended().map(file => file.id)));

  private page = 1;

  ngOnInit() {
    this.loadPage(1).pipe(
      catchError(() => {
        this.searchFailed.set(true);
        return EMPTY;
      }),
      finalize(() => this.searching.set(false)),
    ).subscribe();
  }

  protected loadMore() {
    if (this.loadingMore()) return;

    this.loadingMore.set(true);
    this.loadPage(this.page + 1).pipe(
      catchError(() => EMPTY),
      finalize(() => this.loadingMore.set(false)),
    ).subscribe();
  }

  private loadPage(page: number) {
    return this.monitoredSeriesService.searchReleases(this.series().id, this.titles(), page).pipe(
      takeUntilDestroyed(this.destroyRef),
      tap(result => {
        this.page = page;
        this.hasMore.set(result.hasMore);
        this.failedReleases.update(failed => failed + result.failed);

        // A release moves to the next page when a new one is uploaded in the meantime
        const known = new Set(this.files().map(file => file.id));
        const added = result.releases
          .flatMap(({release, files}) => files.map(file => ({...file, release, id: `${release.releaseId}|${file.path}`})))
          .filter(file => !known.has(file.id));

        this.files.update(files => [...files, ...added].sort((a, b) => this.compare(a, b)));
      }),
    );
  }

  protected canSelect(file: FileRow) {
    return !file.release.isGroupedRelease || this.canUseGrouped();
  }

  protected toggle(file: FileRow) {
    // Only one version of the same volume or chapter can be downloaded
    if (!this.selected.has(file) && (file.volume || file.chapter)) {
      this.selected.removeAll(this.selected.items()
        .filter(other => other.volume === file.volume && other.chapter === file.chapter));
    }

    this.selected.toggle(file);
  }

  protected selectRecommended() {
    this.selected.reset();
    this.selected.addAll(this.recommended());
  }

  protected download() {
    if (this.downloading() || this.selected.empty()) return;

    const downloads = new Map<string, DownloadRelease>();
    for (const {release, path} of this.selected.items()) {
      const download = downloads.get(release.releaseId) ?? {release, paths: []};
      download.paths.push(path);
      downloads.set(release.releaseId, download);
    }

    this.downloading.set(true);
    this.monitoredSeriesService.downloadReleases(this.series().id, [...downloads.values()]).pipe(
      tap(result => {
        if (result.failed > 0) {
          this.toastService.warningLoco('series.release-search-modal.toasts.partial', {}, result);
        } else {
          this.toastService.infoLoco('series.detail.download-started', {name: this.series().title});
        }

        this.modal.close();
      }),
      catchError(() => EMPTY),
      finalize(() => this.downloading.set(false)),
    ).subscribe();
  }

  protected close() {
    this.modal.dismiss();
  }

  // Newest release first
  private compare(a: FileRow, b: FileRow) {
    return this.compareDate(a, b)
      || a.release.releaseId.localeCompare(b.release.releaseId)
      || this.compareMarker(b.volume, a.volume)
      || this.compareMarker(b.chapter, a.chapter);
  }

  private compareDate(a: FileRow, b: FileRow) {
    return new Date(b.release.releaseDate).getTime() - new Date(a.release.releaseDate).getTime();
  }

  private compareMarker(a: string, b: string) {
    return a.localeCompare(b, undefined, {numeric: true});
  }

  // Same order as automatic downloads: score, how much of the series is in the release, newest, seeders
  private findRecommended(files: FileRow[]) {
    const claimsByRelease = new Map<string, Set<string>>();
    const filesByClaim = new Map<string, FileRow[]>();
    for (const file of files) {
      const releaseId = file.release.releaseId;
      claimsByRelease.set(releaseId, (claimsByRelease.get(releaseId) ?? new Set()).add(file.claim));
      filesByClaim.set(file.claim, [...(filesByClaim.get(file.claim) ?? []), file]);
    }

    const coverage = (file: FileRow) => claimsByRelease.get(file.release.releaseId)!.size;

    return [...filesByClaim.values()].flatMap(candidates => {
      const sorted = candidates.sort((a, b) => b.score - a.score
        || coverage(b) - coverage(a)
        || this.compareDate(a, b)
        || b.release.seeders - a.release.seeders);

      const picked = new Set<string>();
      return sorted
        .filter(file => file.release.releaseId === sorted[0].release.releaseId)
        .filter(file => {
          const markers = `${file.volume}|${file.chapter}`;
          if (markers === '|') return true;
          if (picked.has(markers)) return false;

          picked.add(markers);
          return true;
        });
    });
  }
}
