import {Component, computed, DestroyRef, effect, EventEmitter, inject, input, linkedSignal, signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {RouterLink} from '@angular/router';
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {DateTime} from 'luxon';
import {filter, finalize, Observable, switchMap, tap} from "rxjs";
import {
  ImportResultStatus,
  ImportMatchConfidence,
  ImportScan,
  ImportScanSource,
  ImportScanStatus, ImportScanResult, ImportError, BulkImportResult
} from "@mnema/features/import-scans/models";
import {ImportScanService} from "@mnema/features/import-scans/import-scan.service";
import {ImportScanStatusPipe} from "@mnema/features/import-scans/import-scan-status.pipe";
import {PaginatorComponent} from "@mnema/shared/_component/paginator/paginator.component";
import {PagedList} from "@mnema/_models/paged-list";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";
import {EventType, SignalRService} from "@mnema/_services/signal-r.service";
import {
  ImportScanResultRowComponent
} from "@mnema/features/import-scans/import-scan-overview/import-scan-result-row/import-scan-result-row.component";
import {
  ImportErrorCardComponent
} from "@mnema/features/import-scans/import-scan-overview/import-error-card/import-error-card.component";
import {
  IntegrationTypePipe
} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/_pipes/integration-type.pipe";
import {ModalService} from "@mnema/_services/modal.service";
import {ToastService} from "@mnema/_services/toast.service";
import {Tracker} from "@mnema/shared/data-structures/tracker";

type ScanTab = 'series' | 'errors';
type StatusFilter = ImportResultStatus | null;
type ConfidenceFilter = ImportMatchConfidence | null;

@Component({
  selector: 'app-import-scan-overview',
  imports: [
    TranslocoDirective,
    RouterLink,
    PaginatorComponent,
    ImportScanStatusPipe,
    UtcToLocalTimePipe,
    ImportScanResultRowComponent,
    ImportErrorCardComponent,
    IntegrationTypePipe,
    NgbTooltip,
  ],
  templateUrl: './import-scan-overview.component.html',
  styleUrl: './import-scan-overview.component.scss',
})
export class ImportScanOverviewComponent {

  private readonly importScanService = inject(ImportScanService);
  private readonly signalRService = inject(SignalRService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly modalService = inject(ModalService);
  private readonly toastService = inject(ToastService);

  scan = input.required<ImportScan>();

  protected current = linkedSignal(() => this.scan());
  protected tab = signal<ScanTab>('series');
  protected statusFilter = signal<StatusFilter>(ImportResultStatus.Queued);
  protected confidenceFilter = signal<ConfidenceFilter>(null);
  protected search = signal('');
  protected bulkImporting = signal(false);
  protected bulkActing = signal(false);
  protected outdated = signal(false);
  protected selectedImportScanResultTracker = Tracker.byId<ImportScanResult>();

  protected allSelectedAutoImportable = computed(() => this.selectedImportScanResultTracker
    .items()
    .every(sr => sr.matchConfidence === ImportMatchConfidence.Exact));

  protected readonly filters: { key: string, value: StatusFilter }[] = [
    {key: 'filter-to-review', value: ImportResultStatus.Queued},
    {key: 'filter-imported', value: ImportResultStatus.Imported},
    {key: 'filter-skipped', value: ImportResultStatus.Skipped},
    {key: 'filter-rejected', value: ImportResultStatus.Rejected},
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
    this.current().status === ImportScanStatus.Queued || this.current().status === ImportScanStatus.Started);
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
    this.progress()?.processed ?? this.current().resultCount + this.current().importErrorCount);
  protected readonly isIntegration = computed(() => this.current().source === ImportScanSource.Integration);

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

    return (pageNumber: number, pageSize: number): Observable<PagedList<ImportScanResult | ImportError>> => {
      if (tab === 'series') {
        return this.importScanService.getResultsPaged(id, pageNumber, pageSize, status ?? undefined, search, confidence ?? undefined);
      }

      return this.importScanService.getErrorsPaged(id, pageNumber, pageSize);
    };
  });

  constructor() {
    effect(() => {
      if (this.current().importErrorCount === 0 && this.tab() === 'errors') {
        this.tab.set('series');
      }
    });

    this.signalRService.events$.pipe(
      takeUntilDestroyed(this.destroyRef),
      filter(e => e.type === EventType.ScanFinished),
      tap(() => this.refresh()),
    ).subscribe();

    this.signalRService.events$.pipe(
      takeUntilDestroyed(this.destroyRef),
      filter(e => e.type === EventType.ScanUpdated && e.data?.scanId === this.current().id),
      tap(e => {
        this.outdated.set(true);
        this.progress.set({processed: e.data.processed ?? null, total: e.data.total ?? null});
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
      switchMap(() => this.importScanService.autoAcceptExact(this.current().id).pipe(
        finalize(() => this.bulkImporting.set(false)),
      )),
      tap(result => {
        if (result.failed > 0) {
          this.toastService.warningLoco('import.scan-overview.import-all-partial', {}, result);
        } else {
          this.toastService.successLoco('import.scan-overview.import-all-done', {}, result);
        }
      }),
      tap(() => this.refresh()),
    ).subscribe();
  }

  protected rejectSelected() {
    this.runBulk(ids => this.importScanService.rejectMany(ids), 'reject-all');
  }

  protected skipSelected() {
    this.runBulk(ids => this.importScanService.skipMany(ids), 'skip-all');
  }

  protected autoImportSelected() {
    this.runBulk(ids => this.importScanService.autoAcceptMany(ids), 'auto-import-all');
  }

  private runBulk(action: (ids: string[]) => Observable<BulkImportResult>, key: string) {
    const ids = this.selectedImportScanResultTracker.ids();
    if (ids.length === 0) return;

    this.bulkActing.set(true);
    action(ids).pipe(
      finalize(() => this.bulkActing.set(false)),
      tap(result => {
        const title = translate(`import.scan-overview.${key}`);
        if (result.failed > 0) {
          this.toastService.warningLoco('import.scan-overview.bulk-partial', {action: title}, result);
        } else {
          this.toastService.successLoco('import.scan-overview.bulk-done', {action: title}, result);
        }
      }),
      tap(() => this.selectedImportScanResultTracker.reset()),
      tap(() => this.refresh()),
    ).subscribe();
  }

  protected refresh() {
    this.outdated.set(false);
    this.importScanService.getById(this.current().id).pipe(
      tap(scan => this.current.set(scan)),
      tap(() => this.reloader.emit()),
    ).subscribe();
  }

  protected readonly ImportResultStatus = ImportResultStatus;
  protected readonly ImportScanStatus = ImportScanStatus;
}
