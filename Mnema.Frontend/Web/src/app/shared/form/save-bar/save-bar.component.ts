import {
  ChangeDetectionStrategy,
  Component,
  computed, effect,
  inject,
  input,
  model,
  OnInit,
  output,
  signal
} from '@angular/core';
import {AbstractControl, FormArray, FormGroup} from '@angular/forms';
import {toObservable, toSignal} from '@angular/core/rxjs-interop';
import {asapScheduler, finalize, map, observeOn, startWith, switchMap, tap} from 'rxjs';
import {TranslocoDirective} from '@jsverse/transloco';
import {HttpClient} from "@angular/common/http";
import {environment} from "@env/environment";
import {GENERIC_METADATA_FIELD, GenericFormFactoryService} from "@mnema/generic-form/generic-form-factory.service";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";

type FormTally = {
  changes: number;
  errors: number;
};

export interface ValidationConfiguration {
  enabled: boolean;
  endpoint: string;
}

interface ConfigurationValidationResponse {
  success: boolean;
  errorMessage: string;
}

@Component({
  selector: 'app-save-bar',
  imports: [TranslocoDirective, NgbTooltip],
  templateUrl: './save-bar.component.html',
  styleUrl: './save-bar.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaveBarComponent {

  private readonly baseUrl = environment.apiUrl;
  private readonly httpClient = inject(HttpClient);
  private readonly genericFormFactory = inject(GenericFormFactoryService);

  form = input.required<FormGroup>();
  saving = input(false);
  pendingImport = input(false);
  inline = input(false);
  alwaysVisible = input(false);
  saveLabel = input<string>();
  /**
   * Enable to add a validate button. The form must have metadata
   */
  validationConfiguration = input<ValidationConfiguration>({enabled: false, endpoint:' '});

  configurationValidationResponse = signal<ConfigurationValidationResponse | null>(null);
  isValidating = signal(false);

  save = output<void>();
  discard = output<void>();

  private readonly tally = toSignal(
    toObservable(this.form).pipe(
      // Events fired while the generic form builds its controls would write a signal inside a computed
      switchMap(form => form.events.pipe(
        observeOn(asapScheduler),
        startWith(null),
        map(() => SaveBarComponent.tally(form)),
      )),
    ),
    {initialValue: {changes: 0, errors: 0} as FormTally},
  );

  protected readonly changes = computed(() => this.tally().changes);
  protected readonly errors = computed(() => this.tally().errors);
  protected readonly visible = computed(() => this.pendingImport() || this.alwaysVisible() || this.changes() > 0);

  constructor() {
    effect(() => {
      this.tally(); // When the form changes, reset the validation

      this.configurationValidationResponse.set(null);
    })
  }

  protected validate() {
    if (!this.validationConfiguration().enabled) return;

    const url = this.validationConfiguration().endpoint;
    // adjustForGenericMetadata mutates its input, never hand it the live form value
    const metadata = this.genericFormFactory.adjustForGenericMetadata(structuredClone(this.form().value))?.[GENERIC_METADATA_FIELD];
    if (!metadata || !url) {
      if (!environment.production) {
        throw new Error("Tried to validate a form without metadata!");
      }
      return;
    }

    this.isValidating.set(true);
    this.httpClient.post<ConfigurationValidationResponse>(this.baseUrl + url, metadata).pipe(
      finalize(() => this.isValidating.set(false)),
      tap(res => this.configurationValidationResponse.set(res))
    ).subscribe();
  }

  private static tally(control: AbstractControl): FormTally {
    if (control instanceof FormGroup || control instanceof FormArray) {
      const children = Object.values(control.controls) as AbstractControl[];
      const childTally = children.reduce<FormTally>((acc, child) => {
        const t = SaveBarComponent.tally(child);
        return {changes: acc.changes + t.changes, errors: acc.errors + t.errors};
      }, {changes: 0, errors: 0});

      // A removed array item leaves no dirty child behind, only a dirty array
      if (control instanceof FormArray && control.dirty && childTally.changes === 0) {
        return {changes: 1, errors: childTally.errors};
      }

      return childTally;
    }

    return {changes: control.dirty ? 1 : 0, errors: control.invalid ? 1 : 0};
  }
}
