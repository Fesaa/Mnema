import {Component, input} from '@angular/core';
import {
  IntegrationType
} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/integration.service";
import {
  IntegrationTypePipe
} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/_pipes/integration-type.pipe";

@Component({
  imports: [
    IntegrationTypePipe
  ],
  selector: 'app-integration-icon',
  styleUrl: './integration-icon.component.scss',
  templateUrl: './integration-icon.component.html',
})
export class IntegrationIconComponent {

  readonly size = input(32);
  readonly integrationType = input.required<IntegrationType>();

  protected asset(name: string) {
    return name.toLocaleLowerCase();
  }

  protected readonly IntegrationType = IntegrationType;
}
