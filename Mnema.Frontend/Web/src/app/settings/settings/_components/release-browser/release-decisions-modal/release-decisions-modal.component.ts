import {ChangeDetectionStrategy, Component, inject, model} from '@angular/core';
import {NgbActiveModal} from '@ng-bootstrap/ng-bootstrap';
import {TranslocoDirective} from '@jsverse/transloco';
import {Provider} from '@mnema/_models/page';
import {ReleaseDecisionsComponent} from '../release-decisions/release-decisions.component';

@Component({
  selector: 'app-release-decisions-modal',
  imports: [
    TranslocoDirective,
    ReleaseDecisionsComponent,
  ],
  templateUrl: './release-decisions-modal.component.html',
  styleUrl: './release-decisions-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseDecisionsModalComponent {

  private readonly modal = inject(NgbActiveModal);

  provider = model.required<Provider>();
  releaseId = model.required<string>();

  close() {
    this.modal.close();
  }
}
