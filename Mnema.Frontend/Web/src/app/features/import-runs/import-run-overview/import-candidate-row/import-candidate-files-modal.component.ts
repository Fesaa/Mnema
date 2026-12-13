import {Component, inject, signal} from '@angular/core';
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {TranslocoDirective} from "@jsverse/transloco";

@Component({
  selector: 'app-import-candidate-files-modal',
  imports: [TranslocoDirective],
  template: `
    <ng-container *transloco="let t">
      <div class="modal-header">
        <div class="min-w-0">
          <h4 class="modal-title">{{ t('import.result-row.files') }} <span class="text-muted fw-normal">({{ files().length }})</span></h4>
          @if (path()) {
            <div class="small text-muted text-break"><i class="fa fa-folder me-1"></i>{{ path() }}</div>
          }
        </div>
        <button type="button" class="btn-close" [attr.aria-label]="t('common.close')" (click)="modal.dismiss()"></button>
      </div>

      <div class="modal-body scrollable-modal">
        @for (file of files(); track file) {
          <div class="d-flex align-items-center gap-2 py-1 small">
            <i class="fa fa-file text-muted"></i>
            <span class="text-break">{{ file }}</span>
          </div>
        }
      </div>

      <div class="modal-footer">
        <button type="button" class="btn btn-outline-secondary" (click)="modal.dismiss()">{{ t('common.close') }}</button>
      </div>
    </ng-container>
  `,
})
export class ImportCandidateFilesModalComponent {

  protected readonly modal = inject(NgbActiveModal);

  files = signal<string[]>([]);
  path = signal('');
}
