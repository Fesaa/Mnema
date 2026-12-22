import {ChangeDetectionStrategy, Component, computed, inject, model} from '@angular/core';
import {RouterLink} from "@angular/router";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {AcquiredRelease, AcquisitionState} from "@mnema/_models/dashboard/release";
import {ReleasesService} from "@mnema/dashboard/release-history/releases.service";
import {
  dayLabel,
  fileStateKey,
  fileStatePill,
  stateKey,
  statePill,
  utcToLocal
} from "@mnema/dashboard/release-history/release-labels";
import {ModalService} from "@mnema/_services/modal.service";
import {FileSizePipe} from "@mnema/_pipes/file-size.pipe";
import {ProviderNamePipe} from "@mnema/_pipes/provider-name.pipe";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";

/** Closes with true once the release has been deleted */
@Component({
  selector: 'app-release-details-modal',
  imports: [
    TranslocoDirective,
    RouterLink,
    FileSizePipe,
    ProviderNamePipe,
    UtcToLocalTimePipe,
  ],
  templateUrl: './release-details-modal.component.html',
  styleUrl: './release-details-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseDetailsModalComponent {

  private readonly releasesService = inject(ReleasesService);
  private readonly modalService = inject(ModalService);
  private readonly modal = inject(NgbActiveModal);

  release = model.required<AcquiredRelease>();

  protected readonly day = computed(() => dayLabel(utcToLocal(this.release().createdUtc)));

  protected readonly AcquisitionState = AcquisitionState;
  protected readonly stateKey = stateKey;
  protected readonly statePill = statePill;
  protected readonly fileStateKey = fileStateKey;
  protected readonly fileStatePill = fileStatePill;

  protected baseName(path: string) {
    return path.split(/[\\/]/).pop() ?? path;
  }

  protected close() {
    this.modal.dismiss();
  }

  protected async delete() {
    if (!await this.modalService.confirm({
      question: translate('downloads.page.history.confirm-delete', {title: this.release().title})
    })) return;

    this.releasesService.deleteRelease(this.release().id).subscribe(() => this.modal.close(true));
  }
}
