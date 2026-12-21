import {Component, computed, inject, input, output, signal} from '@angular/core';
import {ImportRunError, ImportRunErrorType, ImportSource} from "@mnema/_models/import-runs/import-run";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";
import {TranslocoDirective} from "@jsverse/transloco";
import {
  ImportRunErrorTypePipe
} from "@mnema/features/import-runs/import-run-overview/import-run-error-card/import-run-error-type.pipe";
import {ModalService} from "@mnema/_services/modal.service";
import {ImportRunService} from "@mnema/features/import-runs/import-run.service";
import {tap} from "rxjs";

@Component({
  selector: 'app-import-run-error-card',
  imports: [
    UtcToLocalTimePipe,
    TranslocoDirective,
    ImportRunErrorTypePipe
  ],
  templateUrl: './import-run-error-card.component.html',
  styleUrl: './import-run-error-card.component.scss',
})
export class ImportRunErrorCardComponent {

  private readonly modalService = inject(ModalService);
  private readonly importRunService = inject(ImportRunService);

  error = input.required<ImportRunError>();
  /** Only errors of directory scans can be retried */
  source = input<ImportSource>(ImportSource.Directory);
  showStackTrace = signal(false);

  action = output<void>();

  private readonly noRetryTypes = new Set([ImportRunErrorType.UnknownDirectory, ImportRunErrorType.IntegrationFailure]);
  private readonly folderActionTypes = new Set([
    ImportRunErrorType.MixedContentFormats,
    ImportRunErrorType.FailedToParseContentFormat,
    ImportRunErrorType.FailedToParseSeries,
  ]);

  canRetry = computed(() => this.source() === ImportSource.Directory && !this.noRetryTypes.has(this.error().type));
  canOpenFolder = computed(() => this.folderActionTypes.has(this.error().type));

  protected openFolder() {
    this.modalService.getDirectory$(this.error().reference, {
      filter: true, copy: true, showFiles: true, create: false,
    }).subscribe();
  }

  protected dismiss() {
    this.importRunService.dismissImportRunError(this.error().id).pipe(
     tap(() => this.action.emit())
    ).subscribe();
  }

  protected retry() {
    this.importRunService.retryImportRunError(this.error().id).pipe(
      tap(() => this.action.emit())
    ).subscribe();
  }

}
