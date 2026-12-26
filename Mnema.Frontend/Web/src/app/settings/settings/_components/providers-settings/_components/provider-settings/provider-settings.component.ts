import {ChangeDetectionStrategy, Component, DestroyRef, EventEmitter, inject} from '@angular/core';
import {TranslocoDirective} from "@jsverse/transloco";
import {Provider} from "@mnema/_models/downloads/page";
import {FormService} from "@mnema/_services/form.service";
import {ModalService} from "@mnema/_services/modal.service";
import {finalize, forkJoin, switchMap} from "rxjs";
import {
  ProviderSettingsService
} from "@mnema/settings/settings/_components/providers-settings/_components/provider-settings/provider-settings.service";
import {MetadataBag} from "@mnema/_models/downloads/search";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {ProviderSettings} from "@mnema/_models/settings/provider-settings";
import {ProviderNamePipe} from "@mnema/_pipes/provider-name.pipe";
import {GenericFormModalComponent} from "@mnema/generic-form/generic-form-modal/generic-form-modal.component";
import {ItemListComponent} from "@mnema/shared/_component/item-list/item-list.component";
import {PageLoader} from "@mnema/shared/_component/paginator/paginator.component";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";

@Component({
  selector: 'app-provider-settings',
  imports: [
    TranslocoDirective,
    ProviderNamePipe,
    ItemListComponent,
  ],
  providers: [ProviderNamePipe],
  templateUrl: './provider-settings.component.html',
  styleUrl: './provider-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProviderSettingsComponent {

  private readonly formService = inject(FormService);
  private readonly providerSettingsService = inject(ProviderSettingsService);
  private readonly modalService = inject(ModalService);
  private readonly providerNamePipe = inject(ProviderNamePipe);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly pageReloader = new EventEmitter<void>();
  protected readonly pageLoader: PageLoader<ProviderSettings> = (pageNumber, pageSize) =>
    this.providerSettingsService.getAll(pageNumber, pageSize);

  protected trackBy(_: number, item: ProviderSettings) {
    return item.provider + '';
  }

  protected setEnabled(item: ProviderSettings, toggle: HTMLInputElement) {
    const disabled = !toggle.checked;
    toggle.disabled = true;

    this.providerSettingsService.get(item.provider).pipe(
      switchMap(metadata => this.providerSettingsService.update(item.provider, {...metadata, disabled: [disabled + '']})),
      finalize(() => toggle.disabled = false),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe({
      next: () => this.pageReloader.emit(),
      error: () => {
        toggle.checked = item.isEnabled;
        // May have been saved before it failed
        this.pageReloader.emit();
      },
    });
  }

  protected edit(provider: Provider) {
    forkJoin([
      this.formService.getProviderSettingsForm(provider),
      this.providerSettingsService.get(provider),
    ]).pipe(
      switchMap(([form, metadata]) => {
        const [modal, component] = this.modalService.open(GenericFormModalComponent, DefaultModalOptions);

        component.title.set(this.providerNamePipe.transform(provider));
        component.formDefinition.set(form);
        component.initialValue.set({metadata});
        component.translationKey.set('settings.provider-settings-form');

        return this.modalService.onClose$<{metadata: MetadataBag}>(modal);
      }),
      switchMap(({metadata}) => this.providerSettingsService.update(provider, metadata)),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe(() => this.pageReloader.emit());
  }
}
