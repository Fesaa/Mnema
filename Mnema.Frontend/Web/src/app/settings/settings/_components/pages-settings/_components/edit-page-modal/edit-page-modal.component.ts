import {ChangeDetectionStrategy, Component, computed, inject, linkedSignal, model} from '@angular/core';
import {InUseProviders, Page} from "@mnema/_models/downloads/page";
import {NgbActiveModal,} from "@ng-bootstrap/ng-bootstrap";
import {PageService} from "../../../../../../_services/page.service";
import {TranslocoDirective} from "@jsverse/transloco";
import {form, FormField, required} from "@angular/forms/signals";
import {trackEdits} from "@mnema/shared/form/form-edits";
import {SettingSelectComponent} from "@mnema/shared/form/setting-enum-select/setting-select.component";
import {SafeHtmlPipe} from "../../../../../../_pipes/safe-html-pipe";
import {FormFieldComponent} from "@mnema/shared/form/form-field/form-field.component";
import {SaveBarComponent} from "@mnema/shared/form/save-bar/save-bar.component";
import {ModalService} from "../../../../../../_services/modal.service";
import {ProviderNamePipe} from "../../../../../../_pipes/provider-name.pipe";
import {ToastService} from "../../../../../../_services/toast.service";

@Component({
  selector: 'app-edit-page-modal',
  imports: [
    TranslocoDirective,
    FormField,
    SettingSelectComponent,
    SafeHtmlPipe,
    FormFieldComponent,
    SaveBarComponent,
    ProviderNamePipe
  ],
  templateUrl: './edit-page-modal.component.html',
  styleUrl: './edit-page-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EditPageModalComponent {

  private readonly modalService = inject(ModalService);
  private readonly modal = inject(NgbActiveModal);
  private readonly pageService = inject(PageService);
  private readonly toastService = inject(ToastService);

  page = model.required<Page>();

  private readonly saved = computed(() => {
    const {title, icon, customRootDir, provider} = this.page();
    return {title, icon, customRootDir, provider};
  });
  private readonly pageModel = linkedSignal(() => this.saved());

  protected readonly pageForm = form(this.pageModel, path => required(path.title));
  protected readonly edits = trackEdits(() => this.pageForm, this.saved);

  async pickCustomRootDir() {
    const dir = await this.modalService.getDirectory('', {showFiles: false, create: true});
    if (dir) {
      this.pageForm.customRootDir().value.set(dir);
    }
  }

  break(s: string) {
    if (s) return s.split(',').filter(s => s.trim() !== '');

    return [];
  }

  close() {
    this.modal.close();
  }

  save() {
    if (!this.pageForm().valid()) return;

    const page = {...this.pageModel(), id: this.page().id, sortValue: this.page().sortValue} as Page;

    const action$ = this.page().id === ""
      ? this.pageService.new(page)
      : this.pageService.update(page);

    action$.subscribe({
      next: (page) => {
        this.toastService.successLoco("settings.pages.toasts.save.success");
        this.pageService.refreshPages().subscribe();
      },
      error: (error) => {
        this.toastService.errorLoco("settings.pages.toasts.save.error", {}, {msg: error.error.message});
      }
    }).add(() => this.close())
  }

  protected readonly InUseProviders = InUseProviders;
}
