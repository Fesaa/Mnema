import {ChangeDetectionStrategy, Component, inject, model, OnInit} from '@angular/core';
import {InUseProviders, Page, Provider} from "../../../../../../_models/page";
import {NgbActiveModal,} from "@ng-bootstrap/ng-bootstrap";
import {PageService} from "../../../../../../_services/page.service";
import {TranslocoDirective} from "@jsverse/transloco";
import {FormControl, FormGroup, NonNullableFormBuilder, ReactiveFormsModule, Validators} from "@angular/forms";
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
    ReactiveFormsModule,
    SafeHtmlPipe,
    FormFieldComponent,
    SaveBarComponent,
    ProviderNamePipe
  ],
  templateUrl: './edit-page-modal.component.html',
  styleUrl: './edit-page-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EditPageModalComponent implements OnInit {

  private readonly modalService = inject(ModalService);
  private readonly modal = inject(NgbActiveModal);
  private readonly pageService = inject(PageService);
  private readonly toastService = inject(ToastService);
  private readonly fb = inject(NonNullableFormBuilder);

  page = model.required<Page>();

  pageForm!: FormGroup<{
    title: FormControl<string>,
    icon: FormControl<string>,
    customRootDir: FormControl<string>,
    provider: FormControl<Provider>,
  }>;

  ngOnInit(): void {
    const page = this.page();

    this.pageForm = this.fb.group({
      title: this.fb.control(page.title, [Validators.required]),
      icon: this.fb.control(page.icon),
      customRootDir: this.fb.control(page.customRootDir),
      provider: this.fb.control(page.provider),
    });
  }


  async pickCustomRootDir() {
    const dir = await this.modalService.getDirectory('', {showFiles: false, create: true});
    if (dir) {
      this.pageForm.controls.customRootDir.setValue(dir);
      this.pageForm.controls.customRootDir.markAsDirty();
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
    if (!this.pageForm.valid) return;

    const page = this.pageForm.value as any;
    page.id = this.page().id;
    page.sortValue = this.page().sortValue;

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
