import {Component, EventEmitter, inject, OnInit, signal} from '@angular/core';
import {ImportScanService} from "@mnema/features/import-scans/import-scan.service";
import {ItemListComponent} from "@mnema/shared/_component/item-list/item-list.component";
import {ImportScan, ImportScanSource, ImportScanStatus} from "@mnema/features/import-scans/models";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {ImportScanStatusPipe} from "@mnema/features/import-scans/import-scan-status.pipe";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";
import {RouterLink} from "@angular/router";
import {ModalService} from "@mnema/_services/modal.service";
import {EMPTY, filter, map, Observable, of, switchMap, tap} from "rxjs";
import {ListSelectModalComponent} from "@mnema/shared/_component/list-select-modal/list-select-modal.component";
import {GenericFormModalComponent} from "@mnema/generic-form/generic-form-modal/generic-form-modal.component";
import {DefaultModalOptions} from "@mnema/_models/default-modal-options";
import {ToastService} from "@mnema/_services/toast.service";
import {
  IntegrationType
} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/integration.service";
import {
  IntegrationTypePipe
} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/_pipes/integration-type.pipe";
import {EventType, SignalRService} from "@mnema/_services/signal-r.service";
import {IntegrationWarningComponent} from "@mnema/shared/_component/integration-warning/integration-warning.component";
import {
  NgbDropdown,
  NgbDropdownButtonItem,
  NgbDropdownItem,
  NgbDropdownMenu,
  NgbDropdownToggle
} from "@ng-bootstrap/ng-bootstrap";
import {IntegrationIconComponent} from "@mnema/shared/_component/integration-icon/integration-icon.component";

@Component({
  selector: 'app-import-scans-list',
  imports: [
    ItemListComponent,
    TranslocoDirective,
    ImportScanStatusPipe,
    UtcToLocalTimePipe,
    RouterLink,
    IntegrationTypePipe,
    IntegrationWarningComponent,
    NgbDropdown,
    NgbDropdownButtonItem,
    NgbDropdownItem,
    NgbDropdownMenu,
    NgbDropdownToggle,
    IntegrationIconComponent,
  ],
  templateUrl: './import-scans-list.component.html',
  styleUrl: './import-scans-list.component.scss',
})
export class ImportScansListComponent implements OnInit {

  private readonly importScansService = inject(ImportScanService);
  private readonly modalService = inject(ModalService);
  private readonly signalRService = inject(SignalRService);
  private readonly toastService = inject(ToastService);

  pageLoader = (pageNumber: number, pageSize: number) => {
    return this.importScansService.getPagedScans(pageNumber, pageSize);
  };

  reloader = new EventEmitter<void>();

  protected readonly importableIntegrations = signal<IntegrationType[]>([]);

  constructor() {
    this.signalRService.events$.pipe(
      // No progress means the status changed (started, finished), progress updates don't change the list
      filter(e => e.type === EventType.ScanUpdated && e.data?.processed == null),
      tap(e => this.reloader.emit())
    ).subscribe();
  }

  ngOnInit() {
    this.importScansService.getImportableIntegrations().pipe(
      tap(types => this.importableIntegrations.set(types))
    ).subscribe();
  }

  trackById(index: number, item: ImportScan): string {
    return item.id;
  }

  protected folderName(path: string | undefined): string {
    path ??= '';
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

  protected readonly ImportScanSource = ImportScanSource;

  protected scanDirectory() {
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

  protected importFromIntegration(type: IntegrationType) {
    this.importScansService.getIntegrationImportForm(type).pipe(
      switchMap(form => {
        const [modal, component] = this.modalService.open(GenericFormModalComponent, DefaultModalOptions);

        component.double.set(false);
        component.formDefinition.set(form);
        component.initialValue.set({metadata: {}});
        component.translationKey.set('import.start-modal');

        return this.modalService.onClose$<{ metadata: Record<string, string[]> }>(modal);
      }),
      switchMap(value => this.importScansService.startIntegrationImport(type, value.metadata)),
      tap(() => this.toastService.successLoco('import.scans-list.import-started')),
    ).subscribe();
  }

  protected readonly IntegrationType = IntegrationType;
}
