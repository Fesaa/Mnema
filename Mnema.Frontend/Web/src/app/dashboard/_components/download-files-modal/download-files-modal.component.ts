import {ChangeDetectionStrategy, Component, computed, inject, model, OnInit, signal} from '@angular/core';
import {form, FormField} from "@angular/forms/signals";
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {TranslocoDirective, TranslocoService} from "@jsverse/transloco";
import {InfoStat} from "@mnema/_models/downloads/stats";
import {ExternalDownloadFile} from "@mnema/_models/downloads/external-download-file";
import {MonitoredChapterOption} from "@mnema/_models/downloads/download-files";
import {UpdateDownloadFileMarkers} from "@mnema/_models/downloads/update-download-file-markers";
import {MonitoredChapterStatus} from "@mnema/_models/monitored-series/monitored-series";
import {ContentService} from "../../../_services/content.service";
import {ToastService} from "../../../_services/toast.service";
import {LoadingSpinnerComponent} from "../../../shared/_component/loading-spinner/loading-spinner.component";

type EditableDownloadFile = {
  path: string;
  volumeMarker: string;
  chapterMarker: string;
  selectedChapterId: string;
}

@Component({
  selector: 'app-download-files-modal',
  imports: [FormField, TranslocoDirective, LoadingSpinnerComponent],
  templateUrl: './download-files-modal.component.html',
  styleUrl: './download-files-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DownloadFilesModalComponent implements OnInit {

  private readonly contentService = inject(ContentService);
  private readonly toastService = inject(ToastService);
  private readonly modal = inject(NgbActiveModal);
  private readonly transloco = inject(TranslocoService);

  info = model.required<InfoStat>();

  protected files = signal<EditableDownloadFile[]>([]);
  protected readonly filesForm = form(this.files);
  protected monitoredChapters = signal<MonitoredChapterOption[] | null>(null);
  protected loading = signal(true);
  protected submitting = signal(false);
  protected isMonitored = computed(() => this.monitoredChapters() !== null);

  ngOnInit(): void {
    this.contentService.getDownloadFiles(this.info().provider, this.info().id).subscribe({
      next: result => {
        this.monitoredChapters.set(result.monitoredChapters);
        this.files.set(result.files.map(file => this.toEditable(file, result.monitoredChapters ?? [])));
        this.loading.set(false);
      },
      error: err => {
        this.toastService.genericError(err?.error?.message ?? 'Unknown error');
        this.loading.set(false);
      }
    });
  }

  submit(): void {
    const files: UpdateDownloadFileMarkers[] = this.isMonitored()
      ? this.files().map(file => ({
        path: file.path,
        monitoredChapterId: file.selectedChapterId || null,
      }))
      : this.files().map(file => ({
        path: file.path,
        volumeMarker: file.volumeMarker,
        chapterMarker: file.chapterMarker,
      }));

    this.submitting.set(true);
    this.contentService.updateDownloadFileMarkers(this.info().provider, this.info().id, files).subscribe({
      next: () => {
        this.toastService.successLoco('downloads.active.marker-editor.toasts.success');
        this.modal.close();
      },
      error: err => {
        this.submitting.set(false);
        this.toastService.genericError(err?.error?.message ?? 'Unknown error');
      }
    });
  }

  close(): void {
    this.modal.dismiss();
  }

  chapterLabel(chapter: MonitoredChapterOption): string {
    const volume = chapter.volume
      ? `${this.transloco.translate('downloads.active.marker-editor.volume-short')} ${chapter.volume}`
      : '';
    const chapterMarker = chapter.chapter
      ? `${this.transloco.translate('downloads.active.marker-editor.chapter-short')} ${chapter.chapter}`
      : '';

    const label = [volume, chapterMarker, chapter.title].filter(Boolean).join(' - ');

    return chapter.status === MonitoredChapterStatus.Available
      ? this.transloco.translate('downloads.active.marker-editor.replaces-file', {chapter: label})
      : label;
  }

  private toEditable(file: ExternalDownloadFile, chapters: MonitoredChapterOption[]): EditableDownloadFile {
    const stored = file.monitoredChapterId;
    const selected = stored && chapters.some(c => c.id === stored)
      ? stored
      : this.findChapterId(file, chapters) ?? '';

    return {
      path: file.path,
      volumeMarker: file.volumeMarker ?? '',
      chapterMarker: file.chapterMarker ?? '',
      selectedChapterId: selected,
    };
  }

  private findChapterId(file: ExternalDownloadFile, chapters: MonitoredChapterOption[]): string | null {
    const volume = file.volumeMarker ?? '';
    const chapterMarker = file.chapterMarker ?? '';

    // Replacing a file that is already there has to be chosen by hand
    return chapters.find(c => c.status !== MonitoredChapterStatus.Available
      && c.volume === volume && c.chapter === chapterMarker)?.id ?? null;
  }
}
