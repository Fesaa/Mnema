import {ChangeDetectionStrategy, Component, computed, inject, signal} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbActiveModal, NgbModalOptions, NgbTooltip} from '@ng-bootstrap/ng-bootstrap';
import {FormGroup} from '@angular/forms';
import {GenericFormComponent} from '@mnema/generic-form/generic-form.component';
import {FormDefinition, FormType, ValueType} from '@mnema/_models/generic-form/form';
import {HttpEventType} from '@angular/common/http';
import {NgxFileDropEntry} from 'ngx-file-drop';
import {EventEmitter} from '@angular/core';
import {
  FileDragAndDropUploadComponent
} from '@mnema/shared/_component/file-drag-and-drop-upload/file-drag-and-drop-upload.component';
import {MonitoredSeriesService} from '@mnema/features/monitored-series/monitored-series.service';
import {PersonRole, PublicationStatus} from '@mnema/_models/monitored-series/series';
import {ContentFormatPipe} from '@mnema/features/monitored-series/pipes/content-format.pipe';
import {DefaultModalOptions} from '@mnema/_models/common/default-modal-options';

import {CoverDirective} from "@mnema/_directives/cover.directive";
import {ModalService} from "@mnema/_services/modal.service";
import {StagedUpload} from "@mnema/_models/monitored-series/staged-upload";
import {
  UploadMappingModalComponent,
  UploadMappingModalOptions
} from "@mnema/features/monitored-series/_components/upload-mapping-modal/upload-mapping-modal.component";
import {MetadataKind, MetadataProvider, MetadataSearchResult} from "@mnema/_models/monitored-series/metadata";
import {MonitoredSeries} from "@mnema/_models/monitored-series/monitored-series";

export const UploadFilesModalOptions: NgbModalOptions = {...DefaultModalOptions, size: 'xl', fullscreen: 'md', backdrop: 'static', centered: true};

@Component({
  selector: 'app-upload-files-modal',
  imports: [
    CoverDirective, TranslocoDirective, FileDragAndDropUploadComponent, GenericFormComponent, ContentFormatPipe, NgbTooltip],
  templateUrl: './upload-files-modal.component.html',
  styleUrl: './upload-files-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UploadFilesModalComponent {

  private readonly modal = inject(NgbActiveModal);
  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly modalService = inject(ModalService);

  extensions = ['epub', 'cbz'].join(',');

  monitoredSeries = signal<MonitoredSeries | null>(null);
  searchResult = signal<MetadataSearchResult | null>(null);
  provider = signal<MetadataProvider | null>(null);

  title = computed(() => this.monitoredSeries()?.title ?? this.searchResult()?.title ?? '');
  coverUrl = computed(() => {
    const url = this.monitoredSeries()?.coverUrl
      ?? this.searchResult()?.coverUrl
      ?? this.searchResult()?.chapters[0]?.coverUrl;
    return url || null;
  });

  authors = computed(() => (this.searchResult()?.people ?? [])
    .filter(p => p.roles.includes(PersonRole.Writer))
    .map(p => p.name));
  completed = computed(() => this.searchResult()?.status === PublicationStatus.Completed);
  isBook = computed(() => this.searchResult()?.kind === MetadataKind.Book);

  // Where the files end up, only asked for when there is no monitored series
  protected readonly baseDirForm: FormDefinition = {
    key: 'upload-files-modal',
    descriptionKey: '',
    controls: [{
      key: 'base-dir',
      translationPrefix: 'upload-files-modal',
      field: 'baseDir',
      validators: {required: []},
      advanced: false,
      forceSingle: true,
      fieldType: FormType.Directory,
      valueType: ValueType.String,
      disabled: false,
      inline: false,
      hideText: false,
      hidden: false,
      defaultValue: '',
    }],
  };
  protected readonly baseDirInitialValue = {baseDir: ''};
  private readonly baseDirGroup = signal<FormGroup | null>(null);

  protected onFormGroup(group: FormGroup) {
    this.baseDirGroup.set(group);
  }

  files = signal<NgxFileDropEntry[]>([]);
  uploading = signal(false);
  progress = signal(0);
  failed = signal(false);
  advancedMapping = signal(false);

  resetTrackedFiles = new EventEmitter<void>();

  canImport = computed(() => this.files().length > 0 && !this.uploading()
    && (this.monitoredSeries() !== null || (this.provider() !== null && this.searchResult() !== null)));

  onFileDrop(files: NgxFileDropEntry[]) {
    this.files.set(files);
  }

  async startImport() {
    if (!this.canImport()) return;

    const baseDirGroup = this.monitoredSeries() ? null : this.baseDirGroup();
    if (baseDirGroup?.invalid) {
      baseDirGroup.markAllAsTouched();
      return;
    }

    this.uploading.set(true);
    this.failed.set(false);
    this.progress.set(0);

    const start = !this.advancedMapping();
    const monitoredSeries = this.monitoredSeries();
    const upload$ = monitoredSeries
      ? await this.monitoredSeriesService.upload(monitoredSeries.id, this.files(), start)
      : await this.monitoredSeriesService.uploadForExternalId(this.provider()!, this.searchResult()!.id, baseDirGroup?.value.baseDir ?? '', this.files(), start,
        this.searchResult()!.kind ?? MetadataKind.Series);

    upload$.subscribe({
      next: (event) => {
        if (event.type === HttpEventType.UploadProgress && event.total) {
          this.progress.set(Math.round((100 * event.loaded) / event.total));
        } else if (event.type === HttpEventType.Response) {
          this.uploading.set(false);
          this.progress.set(100);

          if (event.body) {
            this.openMapping(event.body);
            return;
          }

          this.finish();
        }
      },
      error: () => {
        this.uploading.set(false);
        this.failed.set(true);
        this.progress.set(0);
      }
    });
  }

  private openMapping(upload: StagedUpload) {
    this.finish();

    const [, component] = this.modalService.open(UploadMappingModalComponent, UploadMappingModalOptions);
    component.upload = upload;
  }

  private finish() {
    this.files.set([]);
    this.resetTrackedFiles.emit();
    this.modal.close(true);
  }

  close() {
    if (this.uploading()) return;
    this.modal.dismiss();
  }

}
