import {ChangeDetectionStrategy, Component} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {
  ConnectionSettingsComponent
} from '@mnema/settings/settings/_components/integrations-settings/_components/external-connection-settings/connection-settings.component';
import {DownloadClientSettingsComponent} from '@mnema/settings/settings/_components/integrations-settings/_components/download-client/download-client-settings.component';
import {AuthKeysComponent} from "@mnema/settings/settings/_components/integrations-settings/_components/auth-keys/auth-keys.component";

@Component({
  selector: 'app-integrations-settings',
  imports: [
    TranslocoDirective,
    ConnectionSettingsComponent,
    DownloadClientSettingsComponent,
    AuthKeysComponent,
  ],
  templateUrl: './integrations-settings.component.html',
  styleUrl: './integrations-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class IntegrationsSettingsComponent {
}
