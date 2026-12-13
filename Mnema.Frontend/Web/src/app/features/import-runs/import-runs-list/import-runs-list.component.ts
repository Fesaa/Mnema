import {Component, EventEmitter, inject, OnInit, signal} from '@angular/core';
import {ImportRunService} from "@mnema/features/import-runs/import-run.service";
import {ItemListComponent} from "@mnema/shared/_component/item-list/item-list.component";
import {ImportRun, ImportSource, ImportRunStatus} from "@mnema/features/import-runs/models";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {ImportRunStatusPipe} from "@mnema/features/import-runs/import-run-status.pipe";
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
  selector: 'app-import-runs-list',
  imports: [
    ItemListComponent,
    TranslocoDirective,
    ImportRunStatusPipe,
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
  templateUrl: './import-runs-list.component.html',
  styleUrl: './import-runs-list.component.scss',
})
export class ImportRunsListComponent implements OnInit {

  private readonly importRunsService = inject(ImportRunService);
  private readonly modalService = inject(ModalService);
  private readonly signalRService = inject(SignalRService);
  private readonly toastService = inject(ToastService);

  pageLoader = (pageNumber: number, pageSize: number) => {
    return this.importRunsService.getPagedScans(pageNumber, pageSize);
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
    this.importRunsService.getImportableIntegrations().pipe(
      tap(types => this.importableIntegrations.set(types))
    ).subscribe();
  }

  trackById(index: number, item: ImportRun): string {
    return item.id;
  }

  protected folderName(path: string | undefined): string {
    path ??= '';
    const parts = path.split(/[\\/]/).filter(p => p.length > 0);
    return parts.length > 0 ? parts[parts.length - 1] : path;
  }

  protected isRunning(scan: ImportRun): boolean {
    return scan.status === ImportRunStatus.Queued || scan.status === ImportRunStatus.Started;
  }

  delete(id: string) {
    this.modalService.confirm$({
      question: translate('import.scans-list.confirm-delete', {id: id}),
    }).pipe(
      filter(b => b),
      switchMap(() => this.importRunsService.delete(id)),
      tap(() => this.reloader.emit())
    ).subscribe();
  }

  protected readonly ImportRunStatus = ImportRunStatus;

  protected readonly ImportSource = ImportSource;

  protected scanDirectory() {
    this.modalService.getDirectory$('', {
      create: false, copy: false, showFiles: false, filter: true
    }).pipe(
      switchMap(directory => {
        if (!directory) return EMPTY;

        return this.importRunsService.startScan({
          rootDir: directory,
        });
      }),
    ).subscribe();
  }

  protected importFromIntegration(type: IntegrationType) {
    this.importRunsService.getIntegrationImportForm(type).pipe(
      switchMap(form => {
        const [modal, component] = this.modalService.open(GenericFormModalComponent, DefaultModalOptions);

        component.double.set(false);
        component.formDefinition.set(form);
        component.initialValue.set({metadata: {}});
        component.translationKey.set('import.start-modal');

        return this.modalService.onClose$<{ metadata: Record<string, string[]> }>(modal);
      }),
      switchMap(value => this.importRunsService.startIntegrationImport(type, value.metadata)),
      tap(() => this.toastService.successLoco('import.scans-list.import-started')),
    ).subscribe();
  }

  protected readonly IntegrationType = IntegrationType;
}
