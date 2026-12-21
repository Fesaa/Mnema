import {ChangeDetectionStrategy, Component, inject, OnInit, signal} from '@angular/core';
import {UpdateServerSettings} from '@mnema/_models/settings/config';
import {FormGroup} from "@angular/forms";
import {TranslocoDirective} from "@jsverse/transloco";
import {SettingsService} from "../../../../_services/settings.service";
import {finalize, tap} from "rxjs";
import {FormDefinition} from "@mnema/_models/generic-form/form";
import {FormService} from "@mnema/_services/form.service";
import {GenericFormComponent} from "@mnema/generic-form/generic-form.component";
import {SaveBarComponent} from "@mnema/shared/form/save-bar/save-bar.component";

@Component({
  selector: 'app-server-settings',
  imports: [
    TranslocoDirective,
    GenericFormComponent,
    SaveBarComponent,
  ],
  templateUrl: './server-settings.component.html',
  styleUrl: './server-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ServerSettingsComponent implements OnInit {

  protected readonly settingsService = inject(SettingsService);
  private readonly formService = inject(FormService);

  protected serverSettingsFormDefinition = signal<FormDefinition | undefined>(undefined);
  protected serverSettingsForm = signal(new FormGroup({}));
  protected saving = signal(false);

  ngOnInit() {
    this.formService.serverSettingsForm().pipe(
      tap(d => this.serverSettingsFormDefinition.set(d)),
    ).subscribe();
  }

  protected save() {
    const form = this.serverSettingsForm();
    if (form.invalid) return;

    this.saving.set(true);
    this.settingsService.updateConfig(form.getRawValue() as UpdateServerSettings).pipe(
      tap(() => form.markAsPristine()),
      finalize(() => this.saving.set(false)),
    ).subscribe();
  }

  protected discard() {
    this.serverSettingsForm.set(new FormGroup({}));
  }
}
