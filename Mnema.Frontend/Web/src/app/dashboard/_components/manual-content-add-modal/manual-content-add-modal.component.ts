import {ChangeDetectionStrategy, Component, inject, signal} from '@angular/core';
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {ModalService} from "../../../_services/modal.service";
import {DownloadModalComponent} from "../../../page/_components/download-modal/download-modal.component";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {form, FormField, required} from "@angular/forms/signals";
import {trackEdits} from "@mnema/shared/form/form-edits";
import {SettingSelectComponent} from "@mnema/shared/form/setting-enum-select/setting-select.component";
import {InUseProviders, Provider} from "@mnema/_models/downloads/page";
import {finalize, tap} from "rxjs";
import {FormFieldComponent} from "@mnema/shared/form/form-field/form-field.component";
import {SaveBarComponent} from "@mnema/shared/form/save-bar/save-bar.component";
import {TranslocoDirective} from "@jsverse/transloco";
import {ProviderNamePipe} from "../../../_pipes/provider-name.pipe";
import {FormService} from "@mnema/_services/form.service";

@Component({
  selector: 'app-manual-content-add-modal',
  imports: [
    FormField,
    SettingSelectComponent,
    FormFieldComponent,
    SaveBarComponent,
    TranslocoDirective,
    ProviderNamePipe
  ],
  templateUrl: './manual-content-add-modal.component.html',
  styleUrl: './manual-content-add-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ManualContentAddModalComponent {

  private readonly formService = inject(FormService);
  private readonly modal = inject(NgbActiveModal);
  private readonly modalService = inject(ModalService);

  private readonly content = signal({id: '', name: '', provider: Provider.Nyaa});
  private readonly initialContent = this.content();

  protected readonly form = form(this.content, path => required(path.id));
  protected readonly edits = trackEdits(() => this.form, () => this.initialContent);

  close() {
    this.modal.close();
  }

  submit() {
    if (!this.form().valid()) return

    const data = this.content();
    this.formService.getDownloadMetadata(data.provider).pipe(
      tap(metadata => {
        const [_, component] = this.modalService.open(DownloadModalComponent, DefaultModalOptions);
        component.metadataFormDefinition.set(metadata);
        component.defaultDir.set('');
        component.rootDir.set('');
        component.info.set({
          id: data.id,
          name: data.name ?? data.id,
          downloadUrl: '',
          description: "",
          size: "",
          tags: [],
          imageUrl: "",
          url: "",
          provider: data.provider,
        });
      }),
      finalize(() => this.close()),
    ).subscribe();
  }

  protected readonly InUseProviders = InUseProviders;
}
