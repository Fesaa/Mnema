import {ChangeDetectionStrategy, Component, inject, OnInit, signal} from '@angular/core';
import {FormGroup, ReactiveFormsModule} from '@angular/forms';
import {PreferencesService} from '../../../../_services/preferences.service';
import {KavitaMetadataPreferences, Preferences} from '@mnema/_models/settings/preferences';
import {TranslocoDirective} from '@jsverse/transloco';
import {finalize, tap} from 'rxjs';
import {FormService} from "@mnema/_services/form.service";
import {FormDefinition} from "@mnema/_models/generic-form/form";
import {GenericFormComponent} from "@mnema/generic-form/generic-form.component";
import {DisplayPreferencesService} from "@mnema/_services/display-preferences.service";
import {UtilityService} from "@mnema/_services/utility.service";
import {SaveBarComponent} from "@mnema/shared/form/save-bar/save-bar.component";

@Component({
  selector: 'app-preference-settings',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    TranslocoDirective,
    GenericFormComponent,
    SaveBarComponent,
  ],
  templateUrl: './preference-settings.component.html',
  styleUrl: './preference-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PreferenceSettingsComponent implements OnInit {

  private readonly preferencesService = inject(PreferencesService);
  private readonly formService = inject(FormService);
  private readonly utilityService = inject(UtilityService);
  protected readonly displayPreferences = inject(DisplayPreferencesService);

  preferences = signal<Preferences | undefined>(undefined);
  preferencesFormDefinition = signal<FormDefinition | undefined>(undefined);

  protected preferencesForm = signal(new FormGroup({}));
  protected importMode = signal(false);
  protected saving = signal(false);

  ngOnInit(): void {
    this.load();

    this.formService.preferencesForm().pipe(
      tap(d => this.preferencesFormDefinition.set(d)),
    ).subscribe();
  }

  private load() {
    this.preferencesService.get().subscribe((preferences: Preferences) => {
      this.preferences.set(preferences);
      this.preferencesForm.set(new FormGroup({}));
    });
  }

  protected save() {
    const form = this.preferencesForm();
    if (form.invalid) return;

    const saved = form.getRawValue() as Preferences;

    this.saving.set(true);
    this.preferencesService.save(saved).pipe(
      tap(() => {
        this.importMode.set(false);
        this.preferences.set(saved);
        form.markAsPristine();
      }),
      finalize(() => this.saving.set(false)),
    ).subscribe();
  }

  protected discard() {
    this.importMode.set(false);
    this.load();
  }

  protected export() {
    let id = 1;

    const preferences = this.preferencesForm().getRawValue() as Preferences;
    const kavitaPreferences: KavitaMetadataPreferences = {
      ageRatingMappings: Object.fromEntries(
        preferences.ageRatingMappings.map(item => [item.tag, item.ageRating])
      ),
      fieldMappings: preferences.metadataFieldMappings.map(m => ({
        id: id++,
        ...m,
      })),
      blacklist: preferences.blackListedTags,
      whitelist: preferences.whiteListedTags
    }

    this.utilityService.downloadObjectAsJson(kavitaPreferences, 'preferences.json');
  }

  protected import() {
    const input = document.createElement('input');
    input.type = 'file';
    input.accept = '.json,application/json';

    input.onchange = (event: Event) => {
      const target = event.target as HTMLInputElement;
      const file = target.files?.[0];

      if (!file) {
        return;
      }

      const reader = new FileReader();
      reader.onload = (e: ProgressEvent<FileReader>) => {
        try {
          const kavitaPreferences: KavitaMetadataPreferences = JSON.parse(e.target?.result as string);

          const importedPreferences: Preferences = {
            ...this.preferences(),
            ageRatingMappings: Object.entries(kavitaPreferences.ageRatingMappings ?? {}).map(
              ([tag, ageRating]) => ({ tag, ageRating: ageRating as any })
            ),
            metadataFieldMappings: kavitaPreferences.fieldMappings,
            blackListedTags: kavitaPreferences.blacklist,
            whiteListedTags: kavitaPreferences.whitelist
          } as Preferences;

          this.importMode.set(true);
          this.preferences.set(importedPreferences);
          this.preferencesForm.set(new FormGroup({}));
        } catch (error) {
          console.error('Error parsing imported JSON preferences:', error);
        }
      };

      reader.readAsText(file);
    };

    input.click();
  }

}
