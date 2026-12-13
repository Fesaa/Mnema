import {ChangeDetectionStrategy, Component, computed, inject, input, OnInit, signal} from '@angular/core';
import {RouterLink} from "@angular/router";
import {TranslocoDirective} from "@jsverse/transloco";
import {IntegrationService, IntegrationType} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/integration.service";
import {map, Observable} from "rxjs";
import {
  IntegrationTypePipe
} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/_pipes/integration-type.pipe";
import {IntegrationIconComponent} from "@mnema/shared/_component/integration-icon/integration-icon.component";
import {DismissDirective} from "@mnema/_directives/dismiss.directive";

export enum WarningSource {
  Configured = 0,
  Locked = 1,
}

/**
 * Warns that no qBittorrent download client is configured. Renders nothing otherwise.
 * Use {@link enabled} to restrict it to when the warning is actually relevant.
 */
@Component({
  selector: 'app-integration-warning',
  imports: [
    RouterLink,
    TranslocoDirective,
    IntegrationTypePipe,
    DismissDirective,
  ],
  templateUrl: './integration-warning.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class IntegrationWarningComponent implements OnInit {

  private readonly integrationService = inject(IntegrationService);

  readonly enabled = input(true);
  readonly integrationType = input(IntegrationType.QBitTorrent);
  readonly warningSource = input(WarningSource.Configured);


  protected readonly showWarning = signal(false);
  protected readonly localStorageKey = computed(() => `${this.warningSource()}-${this.integrationType()}-warning-dismissed`)
  protected readonly transLocoKeySuffix = computed(() => {
    switch (this.warningSource()) {
      case WarningSource.Configured:
        return 'configured';
      case WarningSource.Locked:
        return 'locked';
    }
  });

  ngOnInit() {
    let src$: Observable<boolean>;
    switch (this.warningSource()) {
      case WarningSource.Configured:
        src$ = this.integrationService.isConfigured(this.integrationType());
        break;
      case WarningSource.Locked:
        src$ = this.integrationService.isLocked(this.integrationType());
        break;
    }

    src$.pipe(
      map(b => {
        switch (this.warningSource()) {
          case WarningSource.Configured:
            return !b;
          case WarningSource.Locked:
            return b;
        }
      })
    ).subscribe(b => this.showWarning.set(b));
  }

  protected readonly WarningSource = WarningSource;
}
