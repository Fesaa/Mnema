import {ChangeDetectionStrategy, Component} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {
  MetadataProviderSettingsComponent
} from '@mnema/settings/settings/_components/providers-settings/_components/metadata-provider-settings/metadata-provider-settings.component';
import {ProviderSettingsComponent} from '@mnema/settings/settings/_components/providers-settings/_components/provider-settings/provider-settings.component';

@Component({
  selector: 'app-providers-settings',
  imports: [
    TranslocoDirective,
    MetadataProviderSettingsComponent,
    ProviderSettingsComponent,
  ],
  templateUrl: './providers-settings.component.html',
  styleUrl: './providers-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProvidersSettingsComponent {
}
