import {Component, computed, inject, signal} from '@angular/core';
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {TranslocoDirective} from "@jsverse/transloco";
import {finalize} from "rxjs";
import {ImportFailureReason, ImportOutcome} from "@mnema/_models/import-runs/import-run";
import {ImportRunService} from "@mnema/features/import-runs/import-run.service";
import {ImportFailureReasonPipe, importFailureReasonKey} from "@mnema/features/import-runs/import-failure-reason.pipe";

@Component({
  selector: 'app-import-failures-modal',
  imports: [TranslocoDirective, ImportFailureReasonPipe],
  template: `
    <ng-container *transloco="let t; prefix:'import.failures-modal'">
      <div class="modal-header">
        <div class="min-w-0">
          <h4 class="modal-title">{{ t('title') }}</h4>
          <div class="small text-muted">{{ t('summary', {succeeded: succeeded(), failed: failures().length}) }}</div>
        </div>
        <button type="button" class="btn-close" [attr.aria-label]="t('close')" (click)="modal.close(false)"></button>
      </div>

      <div class="modal-body scrollable-modal">
        <p class="small text-muted">{{ t('description') }}</p>

        @for (group of groups(); track group.reason) {
          <div class="d-flex align-items-start gap-2 py-2 border-top">
            <i class="fa fa-triangle-exclamation text-warning mt-1"></i>
            <div class="min-w-0">
              <div class="fw-semibold">{{ group.reason | importFailureReason }} <span class="text-muted fw-normal">({{ group.count }})</span></div>
              <div class="small text-muted">{{ t('hints.' + group.key) }}</div>
            </div>
          </div>
        }
      </div>

      <div class="modal-footer">
        <button type="button" class="btn btn-outline-secondary" (click)="modal.close(false)">{{ t('keep') }}</button>
        <button type="button" class="btn btn-outline-danger" [disabled]="rejecting() || rejectable().length === 0" (click)="reject()">
          @if (rejecting()) {
            <i class="fa fa-spinner fa-spin me-1"></i>
          } @else {
            <i class="fa fa-xmark me-1"></i>
          }
          {{ t('reject', {count: rejectable().length}) }}
        </button>
      </div>
    </ng-container>
  `,
})
export class ImportFailuresModalComponent {

  protected readonly modal = inject(NgbActiveModal);
  private readonly importRunService = inject(ImportRunService);

  failures = signal<ImportOutcome[]>([]);
  succeeded = signal(0);
  protected rejecting = signal(false);

  protected readonly groups = computed(() => {
    const counts = new Map<ImportFailureReason, number>();
    for (const failure of this.failures()) {
      const reason = failure.failureReason ?? ImportFailureReason.Unexpected;
      counts.set(reason, (counts.get(reason) ?? 0) + 1);
    }

    return [...counts.entries()]
      .map(([reason, count]) => ({reason, count, key: importFailureReasonKey(reason)}))
      .sort((a, b) => b.count - a.count);
  });

  protected readonly rejectable = computed(() => this.failures()
    .filter(f => f.failureReason !== ImportFailureReason.NotFound && f.failureReason !== ImportFailureReason.AlreadyHandled)
    .map(f => f.id));

  protected reject() {
    this.rejecting.set(true);
    this.importRunService.rejectMany(this.rejectable()).pipe(
      finalize(() => this.rejecting.set(false)),
    ).subscribe(() => this.modal.close(true));
  }
}
