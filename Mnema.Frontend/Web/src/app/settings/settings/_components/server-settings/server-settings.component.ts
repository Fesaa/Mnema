import {ChangeDetectionStrategy, Component, inject, OnInit, signal} from '@angular/core';
import {UpdateServerSettings} from '@mnema/_models/settings/config';
import {TranslocoDirective} from "@jsverse/transloco";
import {SettingsService} from "../../../../_services/settings.service";
import {finalize, tap} from "rxjs";
import {FormDefinition} from "@mnema/_models/generic-form/form";
import {FormService} from "@mnema/_services/form.service";
import {createGenericForm} from "@mnema/generic-form/generic-form";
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
  protected readonly form = createGenericForm<UpdateServerSettings>({
    controls: () => this.serverSettingsFormDefinition()?.controls,
    source: () => this.settingsService.config(),
  });
  protected saving = signal(false);

  ngOnInit() {
    this.formService.getServerSettingsForm().pipe(
      tap(d => this.serverSettingsFormDefinition.set(d)),
    ).subscribe();
  }

  protected save() {
    if (this.form.tree()().invalid()) return;

    const language = this.settingsService.config()?.language;

    this.saving.set(true);
    this.settingsService.updateConfig(this.form.value()).pipe(
      tap(() => this.form.markSaved()),
      tap(config => {
        // Texts that are already on screen don't all follow a language change
        if (config.language !== language) window.location.reload();
      }),
      finalize(() => this.saving.set(false)),
    ).subscribe();
  }

  protected discard() {
    this.form.reset();
  }
}
