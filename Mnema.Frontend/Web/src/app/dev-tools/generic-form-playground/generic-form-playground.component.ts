import {ChangeDetectionStrategy, Component, inject, OnDestroy, OnInit, signal} from '@angular/core';

import {NavService} from '@mnema/_services/nav.service';
import {FormDefinition} from '@mnema/_models/generic-form/form';
import {createGenericForm} from '@mnema/generic-form/generic-form';
import {GenericFormComponent} from '@mnema/generic-form/generic-form.component';

@Component({
  selector: 'app-generic-form-playground',
  standalone: true,
  imports: [
    GenericFormComponent
  ],
  templateUrl: './generic-form-playground.component.html',
  styleUrl: './generic-form-playground.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GenericFormPlaygroundComponent implements OnInit, OnDestroy {

  private readonly navService = inject(NavService);

  protected readonly formDefinition = signal<FormDefinition | null>(null);
  protected readonly error = signal<string | null>(null);

  protected readonly json = signal(`{
  "key": "",
  "descriptionKey": "",
  "controls": []
  }`);

  protected readonly form = createGenericForm({
    controls: () => this.formDefinition()?.controls,
    source: () => null,
  });

  ngOnInit() {
    this.navService.setNavVisibility(false);
  }

  ngOnDestroy() {
    this.navService.setNavVisibility(true);
  }

  protected loadDefinition(): void {
    this.error.set(null);

    try {
      const parsed = JSON.parse(this.json()) as FormDefinition;
      this.formDefinition.set(parsed);
    } catch (e) {
      this.error.set(e instanceof Error ? e.message : 'Invalid JSON');
    }
  }
}
