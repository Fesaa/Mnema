import {Component, EventEmitter, inject} from '@angular/core';
import {ImportScanService} from "@mnema/features/import-scans/import-scan.service";
import {ItemListComponent} from "@mnema/shared/_component/item-list/item-list.component";
import {ImportScan, ImportScanStatus} from "@mnema/features/import-scans/models";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {ImportScanStatusPipe} from "@mnema/features/import-scans/import-scan-status.pipe";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";
import {RouterLink} from "@angular/router";
import {ModalService} from "@mnema/_services/modal.service";
import {EMPTY, filter, switchMap, tap} from "rxjs";
import {EventType, SignalRService} from "@mnema/_services/signal-r.service";

@Component({
  selector: 'app-import-scans-list',
  imports: [
    ItemListComponent,
    TranslocoDirective,
    ImportScanStatusPipe,
    UtcToLocalTimePipe,
    RouterLink
  ],
  templateUrl: './import-scans-list.component.html',
  styleUrl: './import-scans-list.component.scss',
})
export class ImportScansListComponent {

  private readonly importScansService = inject(ImportScanService);
  private readonly modalService = inject(ModalService);
  private readonly signalRService = inject(SignalRService);

  pageLoader = (pageNumber: number, pageSize: number) => {
    return this.importScansService.getPagedScans(pageNumber, pageSize);
  };

  reloader = new EventEmitter<void>();

  constructor() {
    this.signalRService.events$.pipe(
      filter(e => e.type === EventType.ScanFinished),
      tap(e => this.reloader.emit())
    ).subscribe();
  }

  trackById(index: number, item: ImportScan): string {
    return item.id;
  }

  protected folderName(path: string): string {
    const parts = path.split(/[\\/]/).filter(p => p.length > 0);
    return parts.length > 0 ? parts[parts.length - 1] : path;
  }

  protected isRunning(scan: ImportScan): boolean {
    return scan.status === ImportScanStatus.Queued || scan.status === ImportScanStatus.Started;
  }

  delete(id: string) {
    this.modalService.confirm$({
      question: translate('import.scans-list.confirm-delete', {id: id}),
    }).pipe(
      filter(b => b),
      switchMap(() => this.importScansService.delete(id)),
      tap(() => this.reloader.emit())
    ).subscribe();
  }

  protected readonly ImportScanStatus = ImportScanStatus;

  protected newScan() {
    this.modalService.getDirectory$('', {
      create: false, copy: false, showFiles: false, filter: true
    }).pipe(
      switchMap(directory => {
        if (!directory) return EMPTY;

        return this.importScansService.startScan({
          rootDir: directory,
        });
      }),
    ).subscribe();
  }
}
