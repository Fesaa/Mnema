import {ChangeDetectionStrategy, Component, DestroyRef, inject, input, OnInit, signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {DatePipe} from '@angular/common';
import {TranslocoDirective} from '@jsverse/transloco';
import {Provider} from '@mnema/_models/page';
import {ReleaseDecision, ReleaseDecisionStatus} from '@mnema/_models/release-filter';
import {ReleaseDecisionStatusPipe} from '@mnema/_pipes/release-decision-status.pipe';
import {BadgeComponent} from '@mnema/shared/_component/badge/badge.component';
import {ReleaseFilterService} from '../../release-filters/release-filter.service';

@Component({
  selector: 'app-release-decisions',
  imports: [
    TranslocoDirective,
    DatePipe,
    BadgeComponent,
    ReleaseDecisionStatusPipe,
  ],
  templateUrl: './release-decisions.component.html',
  styleUrl: './release-decisions.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseDecisionsComponent implements OnInit {

  private readonly releaseFilterService = inject(ReleaseFilterService);
  private readonly destroyRef = inject(DestroyRef);

  provider = input.required<Provider>();
  releaseId = input.required<string>();

  protected decisions = signal<ReleaseDecision[]>([]);
  protected loaded = signal(false);

  ngOnInit(): void {
    this.releaseFilterService.decisions(this.provider(), this.releaseId())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(decisions => {
        this.decisions.set(decisions);
        this.loaded.set(true);
      });
  }

  protected colour(status: ReleaseDecisionStatus) {
    switch (status) {
      case ReleaseDecisionStatus.Rejected:
        return 'error';
      case ReleaseDecisionStatus.Selected:
        return 'primary';
      default:
        return 'secondary';
    }
  }
}
