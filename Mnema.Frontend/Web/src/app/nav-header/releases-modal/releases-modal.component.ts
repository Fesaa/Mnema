import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {TranslocoDirective} from "@jsverse/transloco";
import {
  NgbActiveModal,
  NgbNav,
  NgbNavContent,
  NgbNavItem,
  NgbNavItemRole,
  NgbNavLinkButton,
  NgbNavOutlet
} from "@ng-bootstrap/ng-bootstrap";
import {VersionService} from "@mnema/_services/version.service";
import {ReleaseInfo} from "@mnema/_models/settings/release-info";
import {SafeHtmlPipe} from "@mnema/_pipes/safe-html-pipe";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";

@Component({
  selector: 'app-releases-modal',
  imports: [
    TranslocoDirective,
    NgbNav,
    NgbNavItem,
    NgbNavItemRole,
    NgbNavLinkButton,
    NgbNavContent,
    NgbNavOutlet,
    SafeHtmlPipe,
    UtcToLocalTimePipe,
  ],
  templateUrl: './releases-modal.component.html',
  styleUrl: './releases-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleasesModalComponent {

  private readonly modal = inject(NgbActiveModal);

  protected readonly releases = inject(VersionService).releases;
  protected readonly sections = ['added', 'changed', 'fixed', 'removed'] as const;

  protected hasNotes(release: ReleaseInfo) {
    return !!release.description || this.sections.some(section => release[section].length > 0);
  }

  protected close() {
    this.modal.dismiss();
  }
}
