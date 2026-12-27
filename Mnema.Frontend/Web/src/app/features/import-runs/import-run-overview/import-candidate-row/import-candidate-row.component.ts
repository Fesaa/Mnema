import {NgTemplateOutlet} from "@angular/common";
import {Component, computed, inject, input, model, output} from '@angular/core';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {RouterLink} from "@angular/router";
import {map, Observable, switchMap, tap} from "rxjs";
import {
  ImportMatchConfidence,
  ImportCandidateStatus,
  ImportRun,
  ImportCandidate,
  ImportOutcome,
  UpdateImportCandidate
} from "@mnema/_models/import-runs/import-run";
import {ToastService} from "@mnema/_services/toast.service";
import {
  ImportFailureReasonPipe,
  importFailureReasonKey
} from "@mnema/features/import-runs/import-failure-reason.pipe";
import {ImportRunService} from "@mnema/features/import-runs/import-run.service";
import {ModalService} from "@mnema/_services/modal.service";
import {MetadataService} from "@mnema/features/monitored-series/metadata.service";
import {
  EditMonitoredSeriesModalComponent
} from "@mnema/features/monitored-series/_components/edit-monitored-series-modal/edit-monitored-series-modal.component";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {Provider} from "@mnema/_models/downloads/page";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {ImportCandidateFilesModalComponent} from "./import-candidate-files-modal.component";
import {ReactiveFormsModule} from "@angular/forms";
import {MetadataProvider} from "@mnema/_models/monitored-series/metadata";
import {ContentFormat, Format, MonitoredSeries} from "@mnema/_models/monitored-series/monitored-series";

/**
 * One series of a scan. Shows what is known about it, and offers what can be done about it.
 */
@Component({
  selector: 'app-import-candidate-row',
  imports: [TranslocoDirective, RouterLink, NgTemplateOutlet, NgbTooltip, ReactiveFormsModule, ImportFailureReasonPipe],
  templateUrl: './import-candidate-row.component.html',
  styleUrl: './import-candidate-row.component.scss',
  host: {class: 'result-item', '[class.tainted]': 'failed()'},
})
export class ImportCandidateRowComponent {

  private readonly importRunService = inject(ImportRunService);
  private readonly modalService = inject(ModalService);
  private readonly metadataService = inject(MetadataService);
  private readonly toastService = inject(ToastService);

  scan = input.required<ImportRun>();
  result = model.required<ImportCandidate>();
  selected = input.required<boolean>();
  selectedChange = output<ImportCandidate>();
  disableImport = input.required<boolean>();

  /**
   * Something happened that changes what the scan looks like (counts, which filter the series belongs to)
   */
  changed = output<void>();

  protected readonly MetadataProvider = MetadataProvider;

  protected readonly path = computed(() => {
    const {baseDir, directoryName} = this.result();
    return [baseDir, directoryName].filter(p => !!p).join('/');
  });

  protected readonly canAutoAccept = computed(() => (
    this.result().parsedHardcoverId > 0 || this.result().parsedMangaBakaId > 0)
    && !this.failed());

  /**
   * Whether the links can still be changed
   */
  protected readonly editable = computed(() => {
    const status = this.result().status;
    return status !== ImportCandidateStatus.Imported && status !== ImportCandidateStatus.Skipped;
  });


  protected readonly failed = computed(() => this.result().failureReason != null);
  protected readonly isGuess = computed(() => this.result().matchConfidence === ImportMatchConfidence.Guessed);

  protected openFolder() {
    const [, component] = this.modalService.open(ImportCandidateFilesModalComponent, {size: 'lg', centered: true, scrollable: true});
    component.files.set(this.result().files);
    component.path.set(this.path());
  }

  protected restore() {
    this.importRunService.restoreImportCandidate(this.result().id).pipe(
      tap(() => this.changed.emit())
    ).subscribe();
  }

  protected reject() {
    this.importRunService.rejectImportCandidate(this.result().id).pipe(
      tap(() => this.changed.emit())
    ).subscribe();
  }

  protected autoAccept() {
    this.importRunService.autoAcceptImportCandidate(this.result().id).pipe(
      tap(outcome => this.reportFailure(outcome)),
      tap(() => this.changed.emit())
    ).subscribe();
  }

  protected confirm() {
    this.update({}).pipe(
      switchMap(() => this.importRunService.autoAcceptImportCandidate(this.result().id)),
      tap(outcome => this.reportFailure(outcome)),
      tap(() => this.changed.emit()),
    ).subscribe();
  }

  /**
   * The series is marked with the reason by the server, this makes sure the user sees the outcome right away
   */
  private reportFailure(outcome: ImportOutcome) {
    if (outcome.failureReason == null) {
      this.toastService.successLoco('import.result-row.import-done', {name: this.result().parsedSeriesName});
      return;
    }

    this.toastService.warningLoco('import.result-row.import-failed', {name: this.result().parsedSeriesName}, {
      reason: translate(`pipes.import-failure-reason-pipe.${importFailureReasonKey(outcome.failureReason)}`),
    });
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
      provider: Provider.Nyaa,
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
      switchMap(s => this.importRunService.acceptImportCandidate(result.id, s)),
      tap(outcome => this.reportFailure(outcome)),
      tap(() => this.changed.emit()),
    ).subscribe();
  }

  /**
   * Enums are stored by name in the metadata
   */
  private metadataEnum<T extends Record<string, string | number>>(result: ImportCandidate, key: string, enumType: T): T[keyof T] | undefined {
    const name = result.metadata?.[key]?.[0];
    if (!name) return undefined;

    const value = enumType[name];
    return typeof value === 'number' ? value as T[keyof T] : undefined;
  }

  /**
   * The directory isn't always named after the series, in which case it has to be kept
   */
  private metadataFor(result: ImportCandidate): Record<string, string[]> {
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
  private update(changes: Partial<UpdateImportCandidate>): Observable<unknown> {
    const result = this.result();
    const req: UpdateImportCandidate = {
      parsedSeriesName: result.parsedSeriesName,
      parsedHardcoverId: result.parsedHardcoverId,
      parsedMangaBakaId: result.parsedMangaBakaId,
      ...changes,
    };

    return this.importRunService.updateImportCandidate(result.id, req).pipe(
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

  protected readonly ImportCandidateStatus = ImportCandidateStatus;
  protected readonly ImportMatchConfidence = ImportMatchConfidence;
}
