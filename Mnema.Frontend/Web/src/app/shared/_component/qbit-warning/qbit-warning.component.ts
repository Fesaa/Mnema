import {ChangeDetectionStrategy, Component, inject, input, signal} from '@angular/core';
import {RouterLink} from "@angular/router";
import {TranslocoDirective} from "@jsverse/transloco";
import {IntegrationService, IntegrationType} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/integration.service";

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

  private readonly integrationService = inject(IntegrationService);

  readonly enabled = input(true);

  protected readonly missing = signal(false);

  constructor() {
    this.integrationService.isConfigured(IntegrationType.QBitTorrent).subscribe({
      next: configured => this.missing.set(!configured),
    });
  }
}
