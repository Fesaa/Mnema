import {ChangeDetectionStrategy, Component, inject, model, OnInit, signal} from '@angular/core';
import {DatePipe} from '@angular/common';
import {NgbActiveModal} from '@ng-bootstrap/ng-bootstrap';
import {TranslocoDirective} from '@jsverse/transloco';
import {Provider} from '@mnema/_models/page';
import {ReleaseDecision, ReleaseDecisionStatus} from '@mnema/_models/release-filter';
import {ReleaseFilterService} from '../release-filters/release-filter.service';
import {BadgeComponent} from '@mnema/shared/_component/badge/badge.component';

@Component({
  selector: 'app-release-decisions-modal',
  imports: [
    TranslocoDirective,
    DatePipe,
    BadgeComponent,
  ],
  template: `
    <div class="modal-header" *transloco="let t; prefix: 'settings.releases.decisions'">
      <h5 class="modal-title">{{ t('title') }}</h5>
      <button type="button" class="btn-close" (click)="close()" [attr.aria-label]="t('close-alt')"></button>
    </div>
    <div class="modal-body" *transloco="let t; prefix: 'settings.releases.decisions'">
      @if (decisions().length === 0) {
        <p class="text-muted mb-0">{{ t('empty') }}</p>
      }
      <ul class="list-group">
        @for (d of decisions(); track d.id) {
          <li class="list-group-item d-flex flex-column gap-1">
            <div class="d-flex align-items-center gap-2">
              <app-badge
                [colour]="d.status === ReleaseDecisionStatus.Rejected ? 'error'
                  : d.status === ReleaseDecisionStatus.Selected ? 'primary' : 'secondary'">
                {{ t('status.' + ReleaseDecisionStatus[d.status]) }}
              </app-badge>
              <app-badge colour="secondary">{{ t('score', {score: d.score}) }}</app-badge>
              <small class="text-muted ms-auto">{{ d.createdUtc | date:'short' }}</small>
            </div>
            <small>{{ d.reason }}</small>
          </li>
        }
      </ul>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseDecisionsModalComponent implements OnInit {

  private readonly modal = inject(NgbActiveModal);
  private readonly releaseFilterService = inject(ReleaseFilterService);

  provider = model.required<Provider>();
  releaseId = model.required<string>();

  protected readonly decisions = signal<ReleaseDecision[]>([]);
  protected readonly ReleaseDecisionStatus = ReleaseDecisionStatus;

  ngOnInit(): void {
    this.releaseFilterService.decisions(this.provider(), this.releaseId())
      .subscribe(decisions => this.decisions.set(decisions));
  }

  close() {
    this.modal.close();
  }
}
