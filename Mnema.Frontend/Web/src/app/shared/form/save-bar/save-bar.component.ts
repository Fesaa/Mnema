import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal
} from '@angular/core';
import {finalize, tap} from 'rxjs';
import {TranslocoDirective} from '@jsverse/transloco';
import {HttpClient} from "@angular/common/http";
import {environment} from "@env/environment";
import {FormEdits} from "@mnema/shared/form/form-edits";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";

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

  form = input.required<FormEdits>();
  saving = input(false);
  pendingImport = input(false);
  inline = input(false);
  alwaysVisible = input(false);
  saveLabel = input<string>();
  /**
   * Enable to add a validate button, requires {@link metadata}
   */
  validationConfiguration = input<ValidationConfiguration>({enabled: false, endpoint:' '});
  /** The current metadata of the form, what gets validated */
  metadata = input<unknown>();

  configurationValidationResponse = signal<ConfigurationValidationResponse | null>(null);
  isValidating = signal(false);

  save = output<void>();
  discard = output<void>();

  protected readonly changes = computed(() => this.form().changes());
  protected readonly errors = computed(() => this.form().errors());
  protected readonly visible = computed(() => this.pendingImport() || this.alwaysVisible() || this.changes() > 0);

  constructor() {
    effect(() => {
      this.metadata(); // When the form changes, reset the validation

      this.configurationValidationResponse.set(null);
    })
  }

  protected validate() {
    if (!this.validationConfiguration().enabled) return;

    const url = this.validationConfiguration().endpoint;
    const metadata = this.metadata();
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
}
