import {ChangeDetectionStrategy, Component, computed, inject, model, OnInit, signal} from '@angular/core';
import {TranslocoDirective} from "@jsverse/transloco";
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {SearchInfo} from "@mnema/_models/downloads/Info";
import {DownloadRequest, MetadataBag} from "@mnema/_models/downloads/search";
import {ContentService} from "../../../_services/content.service";
import {ToastService} from "../../../_services/toast.service";
import {FormControlDefinition, FormDefinition} from "@mnema/_models/generic-form/form";
import {tap} from "rxjs";
import {GenericFormComponent} from "../../../generic-form/generic-form.component";
import {createGenericForm} from "../../../generic-form/generic-form";
import {FormService} from "@mnema/_services/form.service";

type DownloadForm = Pick<DownloadRequest, 'baseDir' | 'startImmediately' | 'metadata'>;

@Component({
  selector: 'app-download-modal',
  imports: [
    TranslocoDirective,
    GenericFormComponent
  ],
  templateUrl: './download-modal.component.html',
  styleUrl: './download-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class DownloadModalComponent implements OnInit {

  private readonly toastService = inject(ToastService);
  private readonly contentService = inject(ContentService)
  private readonly formService = inject(FormService);
  private readonly modal = inject(NgbActiveModal);

  info = model.required<SearchInfo>();
  defaultDir = model.required<string>();
  rootDir = model.required<string>();
  metadataFormDefinition = model.required<FormControlDefinition[]>();
  metadata = model<MetadataBag>({});
  saving = signal(false);

  protected readonly formDefinition = signal<FormDefinition | undefined>(undefined);
  generalFormDefinition = computed(() => {
    const form = this.formDefinition();
    if (!form) return null;

    return {
      key: form.key,
      descriptionKey: form.descriptionKey,
      controls: [
        ...form.controls,
        ...this.metadataFormDefinition().filter(d => !d.advanced)
      ],
    };
  })
  advancedFormDefinition = computed(() => {
    const form = this.formDefinition();
    if (!form) return null;

    return {
      key: form.key,
      descriptionKey: form.descriptionKey,
      controls: this.metadataFormDefinition().filter(d => d.advanced)
    }
  })

  baseRequest = computed<DownloadRequest>(() => ({
    id: this.info().id,
    provider: this.info().provider,
    downloadUrl: this.info().downloadUrl,
    title: this.info().name,
    startImmediately: true,
    metadata: this.metadata(),
    baseDir: this.defaultDir(),
  }));

  activeTab: 'general' | 'advanced' = 'general';

  protected readonly form = createGenericForm<DownloadForm>({
    controls: () => {
      const definition = this.formDefinition();
      return definition && [...definition.controls, ...this.metadataFormDefinition()];
    },
    source: () => this.baseRequest(),
  });

  ngOnInit(): void {
    this.formService.getDownloadForm().pipe(
      tap(form => this.formDefinition.set(form)),
    ).subscribe();
  }


  close() {
    this.modal.dismiss();
  }

  download() {
    const form = this.form.value();

    const req: DownloadRequest = {
      ...this.baseRequest(),
      ...form
    };

    // Ensure metadata is merged, with values in the form taking priority
    req.metadata = {
      ...this.metadata(),
      ...form.metadata,
    }

    this.contentService.download(req).pipe(
      tap(() => this.saving.set(false)),
      tap(() => this.toastService.successLoco("search.page.download-dialog.toasts.download-success", {}, {name: this.info().name})),
      tap(() => this.close())
    ).subscribe();

  }

}
