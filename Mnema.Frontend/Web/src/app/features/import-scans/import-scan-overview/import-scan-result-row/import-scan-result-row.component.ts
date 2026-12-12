import {NgTemplateOutlet} from "@angular/common";
import {Component, computed, inject, input, model, output} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {RouterLink} from "@angular/router";
import {map, Observable, switchMap, tap} from "rxjs";
import {
  ImportMatchConfidence,
  ImportResultStatus,
  ImportScan,
  ImportScanResult,
  UpdateImportScanResult
} from "@mnema/features/import-scans/models";
import {ImportScanService} from "@mnema/features/import-scans/import-scan.service";
import {ModalService} from "@mnema/_services/modal.service";
import {MetadataProvider, MetadataService} from "@mnema/features/monitored-series/metadata.service";
import {
  EditMonitoredSeriesModalComponent
} from "@mnema/features/monitored-series/_components/edit-monitored-series-modal/edit-monitored-series-modal.component";
import {DefaultModalOptions} from "@mnema/_models/default-modal-options";
import {ContentFormat, Format, MonitoredSeries} from "@mnema/features/monitored-series/monitored-series.service";
import {Provider} from "@mnema/_models/page";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {ImportScanFilesModalComponent} from "./import-scan-files-modal.component";
import {ReactiveFormsModule} from "@angular/forms";

/**
 * One series of a scan. Shows what is known about it, and offers what can be done about it.
 */
@Component({
  selector: 'app-import-scan-result-row',
  imports: [TranslocoDirective, RouterLink, NgTemplateOutlet, NgbTooltip, ReactiveFormsModule],
  templateUrl: './import-scan-result-row.component.html',
  styleUrl: './import-scan-result-row.component.scss',
  host: {class: 'result-item'},
})
export class ImportScanResultRowComponent {

  private readonly importScanService = inject(ImportScanService);
  private readonly modalService = inject(ModalService);
  private readonly metadataService = inject(MetadataService);

  scan = input.required<ImportScan>();
  result = model.required<ImportScanResult>();
  selected = input.required<boolean>();
  selectedChange = output<ImportScanResult>();

  /**
   * Something happened that changes what the scan looks like (counts, which filter the series belongs to)
   */
  changed = output<void>();

  protected readonly MetadataProvider = MetadataProvider;

  protected readonly path = computed(() => {
    const {baseDir, directoryName} = this.result();
    return [baseDir, directoryName].filter(p => !!p).join('/');
  });

  protected readonly canAutoAccept = computed(() => this.result().parsedHardcoverId > 0 || this.result().parsedMangaBakaId > 0);

  /**
   * Whether the links can still be changed
   */
  protected readonly editable = computed(() => {
    const status = this.result().status;
    return status !== ImportResultStatus.Imported && status !== ImportResultStatus.Skipped;
  });

  protected readonly isGuess = computed(() => this.result().matchConfidence === ImportMatchConfidence.Guessed);

  protected openFolder() {
    const [, component] = this.modalService.open(ImportScanFilesModalComponent, {size: 'lg', centered: true, scrollable: true});
    component.files.set(this.result().files);
    component.path.set(this.path());
  }

  protected restore() {
    this.importScanService.restoreImportScanResult(this.result().id).pipe(
      tap(() => this.changed.emit())
    ).subscribe();
  }

  protected reject() {
    this.importScanService.rejectImportScanResult(this.result().id).pipe(
      tap(() => this.changed.emit())
    ).subscribe();
  }

  protected autoAccept() {
    this.importScanService.autoAcceptImportScanResult(this.result().id).pipe(
      tap(() => this.changed.emit())
    ).subscribe();
  }

  protected confirm() {
    this.update({}).pipe(
      switchMap(() => this.importScanService.autoAcceptImportScanResult(this.result().id)),
      tap(() => this.changed.emit()),
    ).subscribe();
  }

  protected accept() {
    const result = this.result();
    const [modal, component] = this.modalService.open(EditMonitoredSeriesModalComponent, DefaultModalOptions);

    const newMonitoredSeries: MonitoredSeries = {
      externalId: '',
      baseDir: result.baseDir,
      chapters: [],
      contentFormat: this.metadataEnum(result, 'ContentFormat', ContentFormat) ?? ContentFormat.Manga,
      format: this.metadataEnum(result, 'Format', Format) ?? Format.Archive,
      hardcoverId: result.parsedHardcoverId > 0 ? result.parsedHardcoverId + '' : '',
      mangaBakaId: result.parsedMangaBakaId > 0 ? result.parsedMangaBakaId + '' : '',
      lastDataRefreshUtc: "",
      provider: Provider.NYAA,
      summary: "",
      titleOverride: result.parsedSeriesName,
      validTitles: [result.parsedSeriesName],
      id: '',
      title: result.parsedSeriesName,
      metadata: this.metadataFor(result),
      unMatchedChapters: [],
    }

    component.series.set(newMonitoredSeries);
    component.submitOnClose.set(false);

    this.modalService.onClose$<MonitoredSeries>(modal).pipe(
      switchMap(s => this.importScanService.acceptImportScanResult(result.id, s)),
      tap(() => this.changed.emit()),
    ).subscribe();
  }

  /**
   * Enums are stored by name in the metadata
   */
  private metadataEnum<T extends Record<string, string | number>>(result: ImportScanResult, key: string, enumType: T): T[keyof T] | undefined {
    const name = result.metadata?.[key]?.[0];
    if (!name) return undefined;

    const value = enumType[name];
    return typeof value === 'number' ? value as T[keyof T] : undefined;
  }

  /**
   * The directory isn't always named after the series, in which case it has to be kept
   */
  private metadataFor(result: ImportScanResult): Record<string, string[]> {
    if (!result.directoryName || result.directoryName === result.parsedSeriesName) {
      return {};
    }

    return {directory_overwrite: [result.directoryName]};
  }

  protected link(provider: MetadataProvider) {
    this.metadataService.pickSeries(provider, this.result().parsedSeriesName).pipe(
      map(id => parseInt(id)),
      switchMap(id => this.update(provider === MetadataProvider.Mangabaka ? {parsedMangaBakaId: id} : {parsedHardcoverId: id})),
    ).subscribe();
  }

  /**
   * Saves the changes. Ids that are set by the user are no guess any more
   */
  private update(changes: Partial<UpdateImportScanResult>): Observable<unknown> {
    const result = this.result();
    const req: UpdateImportScanResult = {
      parsedSeriesName: result.parsedSeriesName,
      parsedHardcoverId: result.parsedHardcoverId,
      parsedMangaBakaId: result.parsedMangaBakaId,
      ...changes,
    };

    return this.importScanService.updateImportScanResult(result.id, req).pipe(
      tap(() => {
        this.result.set({
          ...result,
          ...req,
          matchConfidence: req.parsedHardcoverId > 0 || req.parsedMangaBakaId > 0
            ? ImportMatchConfidence.Exact
            : ImportMatchConfidence.None,
        });
        this.changed.emit();
      }),
    );
  }

  protected readonly ImportResultStatus = ImportResultStatus;
  protected readonly ImportMatchConfidence = ImportMatchConfidence;
}
