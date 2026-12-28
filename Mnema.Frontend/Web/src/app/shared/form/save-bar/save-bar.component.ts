import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect, HostListener,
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
import {CommandPaletteService} from "@mnema/command-palette/command-palette.service";
import {ModalService} from "@mnema/_services/modal.service";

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
  protected readonly commandPaletteService = inject(CommandPaletteService);
  private readonly modalService = inject(ModalService);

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
  protected readonly canSave = computed(() => this.visible() && !this.saving() && this.errors() === 0);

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

  @HostListener('window:keydown', ['$event'])
  onWindowKeydown(event: KeyboardEvent) {
    if (event.isComposing) return;

    if (event.repeat) return;

    if (event.key.toLowerCase() !== 's' || event.shiftKey || event.altKey) return;

    // Cmd+S on macOS only, Ctrl+S everywhere else
    const modifier = this.commandPaletteService.isMac ? event.metaKey && !event.ctrlKey : event.ctrlKey && !event.metaKey;
    if (!modifier) return;
    event.preventDefault();

    if (!this.canSave()) return;

    // The page behind a modal
    if (!this.inline() && this.modalService.hasOpenModals()) return;

    this.save.emit();
  }
}
