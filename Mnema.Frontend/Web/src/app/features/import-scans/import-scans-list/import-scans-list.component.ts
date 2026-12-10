import {Component, EventEmitter, inject} from '@angular/core';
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

@Component({
  selector: 'app-import-scans-list',
  imports: [
    ItemListComponent,
    TranslocoDirective,
    ImportScanStatusPipe,
    UtcToLocalTimePipe,
    RouterLink,
    IntegrationTypePipe,
  ],
  templateUrl: './import-scans-list.component.html',
  styleUrl: './import-scans-list.component.scss',
})
export class ImportScansListComponent {

  private readonly importScansService = inject(ImportScanService);
  private readonly modalService = inject(ModalService);
  private readonly signalRService = inject(SignalRService);
  private readonly toastService = inject(ToastService);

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

  /**
   * Scans a directory, or reads one of the integrations, whichever the user picks
   */
  protected newScan() {
    this.importScansService.getImportableIntegrations().pipe(
      switchMap(types => types.length === 0 ? of<ScanSource>({directory: true}) : this.chooseSource(types)),
      switchMap(source => 'directory' in source ? this.scanDirectory() : this.importFromIntegration(source.integration)),
    ).subscribe();
  }

  private chooseSource(types: IntegrationType[]): Observable<ScanSource> {
    const [modal, component] = this.modalService.open(ListSelectModalComponent<ScanSource>, {size: 'md', centered: true});

    component.title.set(translate('import.scans-list.choose-source'));
    component.showConfirm.set(false);
    component.inputItems.set([
      {label: translate('import.scans-list.source-directory'), value: {directory: true}},
      ...types.map(type => ({
        label: new IntegrationTypePipe().transform(type),
        value: {integration: type},
      })),
    ]);

    return this.modalService.onClose$<ScanSource>(modal);
  }

  private scanDirectory() {
    return this.modalService.getDirectory$('', {
      create: false, copy: false, showFiles: false, filter: true
    }).pipe(
      switchMap(directory => {
        if (!directory) return EMPTY;

        return this.importScansService.startScan({
          rootDir: directory,
        });
      }),
    );
  }

  private importFromIntegration(type: IntegrationType) {
    return this.importScansService.getIntegrationImportForm(type).pipe(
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
    );
  }
}

type ScanSource = { directory: true } | { integration: IntegrationType };
