import {Component, computed, DestroyRef, effect, EventEmitter, inject, input, linkedSignal, signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {RouterLink} from '@angular/router';
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {DateTime} from 'luxon';
import {filter, finalize, merge, Observable, switchMap, take, tap} from "rxjs";
import {
  ImportCandidateStatus,
  ImportMatchConfidence,
  ImportRun,
  ImportSource,
  ImportRunStatus, ImportCandidate, ImportRunError, BulkImportOutcome
} from "@mnema/_models/import-runs/import-run";
import {ImportRunService} from "@mnema/features/import-runs/import-run.service";
import {ImportRunStatusPipe} from "@mnema/features/import-runs/import-run-status.pipe";
import {PaginatorComponent} from "@mnema/shared/_component/paginator/paginator.component";
import {PagedList} from "@mnema/_models/common/paged-list";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";
import {SignalRService} from "@mnema/_services/signal-r.service";
import {
  ImportCandidateRowComponent
} from "@mnema/features/import-runs/import-run-overview/import-candidate-row/import-candidate-row.component";
import {
  ImportRunErrorCardComponent
} from "@mnema/features/import-runs/import-run-overview/import-run-error-card/import-run-error-card.component";
import {
  IntegrationTypePipe
} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/_pipes/integration-type.pipe";
import {ModalService} from "@mnema/_services/modal.service";
import {ToastService} from "@mnema/_services/toast.service";
import {Tracker} from "@mnema/shared/data-structures/tracker";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {
  ImportFailuresModalComponent
} from "@mnema/features/import-runs/import-run-overview/import-failures-modal/import-failures-modal.component";
import {EventType} from "@mnema/_models/common/signalr";
import {PageScrollDirective} from "@mnema/_directives/page-scroll.directive";
import {VirtualScrollerComponent} from "@kareadita/ngx-virtual-scroller";

type ScanTab = 'series' | 'errors';
type StatusFilter = ImportCandidateStatus | null;
type ConfidenceFilter = ImportMatchConfidence | null;

@Component({
  selector: 'app-import-run-overview',
  imports: [
    TranslocoDirective,
    RouterLink,
    PaginatorComponent,
    ImportRunStatusPipe,
    UtcToLocalTimePipe,
    ImportCandidateRowComponent,
    ImportRunErrorCardComponent,
    IntegrationTypePipe,
    NgbTooltip,
    VirtualScrollerComponent,
    PageScrollDirective,
  ],
  templateUrl: './import-run-overview.component.html',
  styleUrl: './import-run-overview.component.scss',
})
export class ImportRunOverviewComponent {

  private readonly importRunService = inject(ImportRunService);
  private readonly signalRService = inject(SignalRService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly modalService = inject(ModalService);
  private readonly toastService = inject(ToastService);

  scan = input.required<ImportRun>();

  protected current = linkedSignal(() => this.scan());
  protected tab = signal<ScanTab>('series');
  protected statusFilter = signal<StatusFilter>(ImportCandidateStatus.Queued);
  protected confidenceFilter = signal<ConfidenceFilter>(null);
  protected search = signal('');
  protected bulkImporting = signal(false);
  protected bulkActing = signal(false);
  protected outdated = signal(false);
  protected selectedImportCandidateTracker = Tracker.byId<ImportCandidate>();
  // Not kept by the card, which is destroyed once it's scrolled out of view
  protected openStackTraces = Tracker.byId<ImportRunError>();

  protected allSelectedAutoImportable = computed(() => this.selectedImportCandidateTracker
    .items()
    .every(sr => sr.matchConfidence === ImportMatchConfidence.Exact));

  protected readonly filters: { key: string, value: StatusFilter }[] = [
    {key: 'filter-to-review', value: ImportCandidateStatus.Queued},
    {key: 'filter-imported', value: ImportCandidateStatus.Imported},
    {key: 'filter-skipped', value: ImportCandidateStatus.Skipped},
    {key: 'filter-rejected', value: ImportCandidateStatus.Rejected},
    {key: 'filter-all', value: null},
  ];

  protected readonly confidenceFilters: { key: string, value: ConfidenceFilter }[] = [
    {key: 'confidence-any', value: null},
    {key: 'confidence-exact', value: ImportMatchConfidence.Exact},
    {key: 'confidence-guessed', value: ImportMatchConfidence.Guessed},
    {key: 'confidence-none', value: ImportMatchConfidence.None},
  ];

  protected reloader = new EventEmitter<void>();

  private searchTimer?: ReturnType<typeof setTimeout>;

  protected readonly isRunning = computed(() =>
    this.current().status === ImportRunStatus.Queued || this.current().status === ImportRunStatus.Started);
  /**
   * Pushed by the server while scanning. The total is also stored on the scan, for when the page is opened midway
   */
  protected progress = signal<{processed: number | null, total: number | null} | null>(null);
  protected readonly totalSeries = computed(() => {
    const pushed = this.progress()?.total;
    if (pushed != null) return pushed;

    const total = parseInt(this.current().metadata?.['TotalSeries']?.[0] ?? '');
    return Number.isNaN(total) ? null : total;
  });
  protected readonly processedSeries = computed(() =>
    this.progress()?.processed ?? this.current().resultCount + this.current().importRunErrorCount);
  protected readonly isIntegration = computed(() => this.current().source === ImportSource.Integration);

  protected readonly folderName = computed(() => {
    const rootDir = this.current().rootDir ?? '';
    const parts = rootDir.split(/[\\/]/).filter(p => p.length > 0);
    return parts.length > 0 ? parts[parts.length - 1] : rootDir;
  });

  protected readonly duration = computed(() => {
    const scan = this.current();
    if (!scan.finishedUtc) return '';

    const diff = DateTime.fromISO(scan.finishedUtc, {zone: 'utc'})
      .diff(DateTime.fromISO(scan.startedUtc, {zone: 'utc'}), ['minutes', 'seconds']);
    if (diff.minutes > 0) {
      return `${diff.minutes}m ${Math.round(diff.seconds)}s`;
    }
    return `${Math.round(diff.seconds)}s`;
  });

  private readonly scanId = computed(() => this.current().id);

  protected readonly pageLoader = computed(() => {
    const id = this.scanId();
    const tab = this.tab();
    const status = this.statusFilter();
    const confidence = this.confidenceFilter();
    const search = this.search();

    return (pageNumber: number, pageSize: number): Observable<PagedList<ImportCandidate | ImportRunError>> => {
      if (tab === 'series') {
        return this.importRunService.getResultsPaged(id, pageNumber, pageSize, status ?? undefined, search, confidence ?? undefined);
      }

      return this.importRunService.getErrorsPaged(id, pageNumber, pageSize);
    };
  });

  constructor() {
    effect(() => {
      if (this.current().importRunErrorCount === 0 && this.tab() === 'errors') {
        this.tab.set('series');
      }
    });

    this.signalRService.events$.pipe(
      takeUntilDestroyed(this.destroyRef),
      filter(e => e.type === EventType.ScanUpdated && e.data?.scanId === this.current().id),
      tap(e => {
        if (e.data.processed == null) {
          this.refresh();
          return;
        }

        this.outdated.set(true);
        this.progress.set({processed: e.data.processed, total: e.data.total ?? null});
      }),
    ).subscribe();
  }

  protected setSearch(value: string) {
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.search.set(value.trim()), 300);
  }

  /**
   * Something changed on a series or error, update the counts and the list
   */
  protected refreshAfterChange() {
    this.refresh();
  }

  /**
   * Imports everything that has ids from the source itself, the rest has to be looked at first
   */
  protected importAllExact() {
    this.modalService.confirm$({
      question: translate('import.scan-overview.confirm-import-all'),
    }).pipe(
      filter(b => b),
      tap(() => this.bulkImporting.set(true)),
      switchMap(() => this.importRunService.autoAcceptExact(this.current().id).pipe(
        finalize(() => this.bulkImporting.set(false)),
      )),
      tap(result => {
        if (result.failed === 0) {
          this.toastService.successLoco('import.scan-overview.import-all-done', {}, {imported: result.succeeded});
        } else {
          this.reportFailures(result);
        }
      }),
      tap(() => this.refresh()),
    ).subscribe();
  }

  private reportFailures(result: BulkImportOutcome) {
    if (result.failures.length === 0) {
      this.toastService.warningLoco('import.scan-overview.bulk-partial', {action: translate('import.scan-overview.reject-all')}, result);
      return;
    }

    const [modal, component] = this.modalService.open(ImportFailuresModalComponent, {...DefaultModalOptions, size: 'lg', fullscreen: 'md'});
    component.failures.set(result.failures);
    component.succeeded.set(result.succeeded);

    merge(modal.closed, modal.dismissed).pipe(
      take(1),
      tap(() => this.selectedImportCandidateTracker.reset()),
      tap(() => this.refresh()),
    ).subscribe();
  }

  protected rejectSelected() {
    this.runBulk(ids => this.importRunService.rejectMany(ids), 'reject-all');
  }

  protected autoImportSelected() {
    this.runBulk(ids => this.importRunService.autoAcceptMany(ids), 'auto-import-all');
  }

  private runBulk(action: (ids: string[]) => Observable<BulkImportOutcome>, key: string) {
    const ids = this.selectedImportCandidateTracker.ids();
    if (ids.length === 0) return;

    this.bulkActing.set(true);
    action(ids).pipe(
      finalize(() => this.bulkActing.set(false)),
      tap(result => {
        const title = translate(`import.scan-overview.${key}`);
        if (result.failed > 0 && result.failures.length > 0) {
          this.reportFailures(result);
        } else if (result.failed > 0) {
          this.toastService.warningLoco('import.scan-overview.bulk-partial', {action: title}, result);
        } else {
          this.toastService.successLoco('import.scan-overview.bulk-done', {action: title}, result);
        }
      }),
      tap(() => this.selectedImportCandidateTracker.reset()),
      tap(() => this.refresh()),
    ).subscribe();
  }

  protected refresh() {
    this.outdated.set(false);
    this.importRunService.getById(this.current().id).pipe(
      tap(scan => this.current.set(scan)),
      tap(() => this.reloader.emit()),
    ).subscribe();
  }

  protected readonly ImportCandidateStatus = ImportCandidateStatus;
  protected readonly ImportRunStatus = ImportRunStatus;
}
