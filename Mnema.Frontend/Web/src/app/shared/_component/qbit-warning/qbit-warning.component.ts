import {ChangeDetectionStrategy, Component, inject, input, signal} from '@angular/core';
import {RouterLink} from "@angular/router";
import {TranslocoDirective} from "@jsverse/transloco";
import {DownloadClientService, DownloadClientType} from "@mnema/settings/settings/_components/integrations-settings/_components/download-client/download-client.service";

/**
 * Warns that no qBittorrent download client is configured. Renders nothing otherwise.
 * Use {@link enabled} to restrict it to when the warning is actually relevant.
 */
@Component({
  selector: 'app-qbit-warning',
  imports: [
    RouterLink,
    TranslocoDirective,
  ],
  templateUrl: './qbit-warning.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QbitWarningComponent {

  private readonly downloadClientService = inject(DownloadClientService);

  readonly enabled = input(true);

  protected readonly missing = signal(false);

  constructor() {
    this.downloadClientService.isConfigured(DownloadClientType.QBitTorrent).subscribe({
      next: configured => this.missing.set(!configured),
    });
  }
}
