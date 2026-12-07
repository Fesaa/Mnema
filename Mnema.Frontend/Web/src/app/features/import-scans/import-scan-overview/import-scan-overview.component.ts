import {Component, computed, DestroyRef, effect, EventEmitter, inject, input, linkedSignal, signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {RouterLink} from '@angular/router';
import {TranslocoDirective} from "@jsverse/transloco";
import {DateTime} from 'luxon';
import {filter, Observable, tap} from "rxjs";
import {
  DirectoryImportResult,
  DirectoryImportStatus,
  ImportError,
  ImportScan,
  ImportScanStatus
} from "@mnema/features/import-scans/models";
import {ImportScanService} from "@mnema/features/import-scans/import-scan.service";
import {ImportScanStatusPipe} from "@mnema/features/import-scans/import-scan-status.pipe";
import {PaginatorComponent} from "@mnema/shared/_component/paginator/paginator.component";
import {PagedList} from "@mnema/_models/paged-list";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";
import {EventType, SignalRService} from "@mnema/_services/signal-r.service";
import {
  DirectoryImportScanResultOverviewComponent
} from "@mnema/features/import-scans/import-scan-overview/directory-import-scan-result-overview/directory-import-scan-result-overview.component";
import {
  ImportErrorCardComponent
} from "@mnema/features/import-scans/import-scan-overview/import-error-card/import-error-card.component";
import {
  ImportErrorTypePipe
} from "@mnema/features/import-scans/import-scan-overview/import-error-card/import-error-type.pipe";

type ScanTab = 'series' | 'errors';
type StatusFilter = DirectoryImportStatus | null;

@Component({
  selector: 'app-import-scan-overview',
  imports: [
    TranslocoDirective,
    RouterLink,
    PaginatorComponent,
    ImportScanStatusPipe,
    UtcToLocalTimePipe,
    ImportErrorTypePipe,
    DirectoryImportScanResultOverviewComponent,
    ImportErrorCardComponent
  ],
  templateUrl: './import-scan-overview.component.html',
  styleUrl: './import-scan-overview.component.scss',
})
export class ImportScanOverviewComponent {

  private readonly importScanService = inject(ImportScanService);
  private readonly signalRService = inject(SignalRService);
  private readonly destroyRef = inject(DestroyRef);

  scan = input.required<ImportScan>();

  protected current = linkedSignal(() => this.scan());
  protected tab = signal<ScanTab>('series');
  protected statusFilter = signal<StatusFilter>(DirectoryImportStatus.Queued);
  protected search = signal('');
  protected selectedItem = signal<DirectoryImportResult | ImportError | null>(null);
  protected currentList = signal<(DirectoryImportResult | ImportError)[]>([]);

  protected readonly filters: { key: string, value: StatusFilter }[] = [
    {key: 'filter-to-review', value: DirectoryImportStatus.Queued},
    {key: 'filter-imported', value: DirectoryImportStatus.Imported},
    {key: 'filter-rejected', value: DirectoryImportStatus.Rejected},
    {key: 'filter-all', value: null},
  ];

  protected reloader = new EventEmitter<void>();

  private searchTimer?: ReturnType<typeof setTimeout>;
  private pendingIndex = 0;

  protected readonly isRunning = computed(() =>
    this.current().status === ImportScanStatus.Queued || this.current().status === ImportScanStatus.Started);

  protected readonly resolvedCount = computed(() => this.current().importedCount + this.current().rejectedCount);

  protected readonly importedPercent = computed(() => this.percentOfFound(this.current().importedCount));
  protected readonly rejectedPercent = computed(() => this.percentOfFound(this.current().rejectedCount));

  protected readonly folderName = computed(() => {
    const parts = this.current().rootDir.split(/[\\/]/).filter(p => p.length > 0);
    return parts.length > 0 ? parts[parts.length - 1] : this.current().rootDir;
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

  protected readonly pageLoader = computed(() => {
    const id = this.current().id;
    const tab = this.tab();
    const status = this.statusFilter();
    const search = this.search();

    return (pageNumber: number, pageSize: number): Observable<PagedList<any>> => {
      if (tab === 'series') {
        return this.importScanService.getDirectoriesPaged(id, pageNumber, pageSize, status ?? undefined, search);
      }

      return this.importScanService.getErrorsPaged(id, pageNumber, pageSize);
    };
  });

  constructor() {
    effect(() => {
      this.pageLoader();
      this.selectedItem.set(null);
    });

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
  }

  protected setSearch(value: string) {
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.search.set(value.trim()), 300);
  }

  protected setCurrentItems(items: (DirectoryImportResult | ImportError)[]) {
    this.currentList.set(items);

    if (items.length === 0) {
      this.selectedItem.set(null);
      return;
    }

    const selected = this.selectedItem();
    if (selected && items.some(i => i.id === selected.id)) return;

    this.selectedItem.set(items[Math.min(this.pendingIndex, items.length - 1)]);
    this.pendingIndex = 0;
  }

  protected handleCardAction(items: (DirectoryImportResult | ImportError)[]) {
    const selected = this.selectedItem();
    this.pendingIndex = selected ? Math.max(items.findIndex(i => i.id === selected.id), 0) : 0;
    this.selectedItem.set(null);
    this.refresh();
  }

  private refresh() {
    this.importScanService.getById(this.current().id).pipe(
      tap(scan => this.current.set(scan)),
      tap(() => this.reloader.emit()),
    ).subscribe();
  }

  private percentOfFound(count: number) {
    const found = this.current().directoryImportResultCount;
    return found === 0 ? 0 : (count / found) * 100;
  }

  protected readonly DirectoryImportStatus = DirectoryImportStatus;
  protected readonly ImportScanStatus = ImportScanStatus;
}
