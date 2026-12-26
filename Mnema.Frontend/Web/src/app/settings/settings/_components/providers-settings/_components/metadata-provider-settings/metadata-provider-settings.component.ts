import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  OnInit,
  signal
} from '@angular/core';
import {FormService} from "@mnema/_services/form.service";
import {ModalService} from "@mnema/_services/modal.service";
import {catchError, forkJoin, of, switchMap, tap} from "rxjs";
import {TranslocoDirective} from "@jsverse/transloco";
import {MetadataProviderPipe} from "@mnema/_pipes/metadata-provider.pipe";
import {SettingsService} from "@mnema/_services/settings.service";
import {MetadataProviderSettings} from "@mnema/_models/settings/metadata-provider-settings";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {CdkDragDrop, CdkDragHandle, moveItemInArray} from "@angular/cdk/drag-drop";
import {GenericFormModalComponent} from "@mnema/generic-form/generic-form-modal/generic-form-modal.component";
import {ItemListComponent} from "@mnema/shared/_component/item-list/item-list.component";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {MetadataProvider} from "@mnema/_models/monitored-series/metadata";

@Component({
  selector: 'app-metadata-provider-settings',
  imports: [
    TranslocoDirective,
    MetadataProviderPipe,
    CdkDragHandle,
    ItemListComponent,
  ],
  providers: [MetadataProviderPipe],
  templateUrl: './metadata-provider-settings.component.html',
  styleUrl: './metadata-provider-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MetadataProviderSettingsComponent implements OnInit {

  private readonly formService = inject(FormService);
  private readonly settingsService = inject(SettingsService);
  private readonly modalService = inject(ModalService);
  private readonly metadataProviderPipe = inject(MetadataProviderPipe);
  private readonly destroyRef = inject(DestroyRef);

  sortedMetadataProviders = signal<MetadataProvider[]>([]);

  ngOnInit() {
    this.settingsService.getMetadataProviderOrder().pipe(
      takeUntilDestroyed(this.destroyRef),
      tap(order => this.sortedMetadataProviders.set(order))
    ).subscribe();
  }

  protected edit(metadataProvider: MetadataProvider) {
    forkJoin([
      this.formService.getMetadataProviderSettingsForm(metadataProvider),
      this.settingsService.getMetadataSettings(metadataProvider),
    ]).pipe(
      switchMap(([form, settings]) => {
        const [modal, component] = this.modalService.open(GenericFormModalComponent, DefaultModalOptions);

        component.title.set(this.metadataProviderPipe.transform(metadataProvider));
        component.formDefinition.set(form);
        component.initialValue.set(settings);
        component.translationKey.set('settings.metadata-provider');

        return this.modalService.onClose$<MetadataProviderSettings>(modal);
      }),
      switchMap(settings => this.settingsService.saveMetadataSettings(settings)),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe();
  }

  trackBy(idx: number, metadataProvider: MetadataProvider) {
    return metadataProvider + '';
  }

  protected drop($event: CdkDragDrop<MetadataProvider[]>) {
    const metadataProviders = [...this.sortedMetadataProviders()];
    const copy = [...metadataProviders];

    moveItemInArray(metadataProviders, $event.previousIndex, $event.currentIndex);
    this.sortedMetadataProviders.set(metadataProviders);

    this.settingsService.sortMetadataProviders(metadataProviders).pipe(
      catchError(() => {
        this.sortedMetadataProviders.set(copy);
        return of(null);
      })
    ).subscribe();
  }
}
