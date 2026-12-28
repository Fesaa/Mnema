import {ChangeDetectionStrategy, Component, computed, inject, signal} from '@angular/core';
import {NgbActiveModal, NgbModalOptions} from '@ng-bootstrap/ng-bootstrap';
import {TranslocoDirective, TranslocoService} from '@jsverse/transloco';
import {StagedUpload, StagedUploadBook} from '@mnema/_models/monitored-series/staged-upload';
import {MonitoredSeriesService} from '@mnema/features/monitored-series/monitored-series.service';
import {ToastService} from '@mnema/_services/toast.service';
import {DefaultModalOptions} from '@mnema/_models/common/default-modal-options';

export const UploadMappingModalOptions: NgbModalOptions = {
  ...DefaultModalOptions, size: 'xl', fullscreen: 'md', backdrop: 'static', keyboard: false, centered: true, scrollable: true,
};

type MappedFile = {
  path: string;
  fileName: string;
  volumeMarker: string;
  chapterMarker: string;
  bookIndex: string;
}

@Component({
  selector: 'app-upload-mapping-modal',
  imports: [TranslocoDirective],
  templateUrl: './upload-mapping-modal.component.html',
  styleUrl: './upload-mapping-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UploadMappingModalComponent {

  private readonly modal = inject(NgbActiveModal);
  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly toastService = inject(ToastService);
  private readonly transloco = inject(TranslocoService);

  private readonly _upload = signal<StagedUpload | null>(null);
  protected readonly files = signal<MappedFile[]>([]);
  protected readonly books = computed(() => this._upload()?.books ?? []);
  protected readonly busy = signal(false);

  set upload(upload: StagedUpload) {
    this._upload.set(upload);
    // In book order, files without a match last
    const sorted = [...upload.files].sort((a, b) =>
      (a.matchedBookIndex ?? Number.MAX_SAFE_INTEGER) - (b.matchedBookIndex ?? Number.MAX_SAFE_INTEGER)
      || a.fileName.localeCompare(b.fileName, undefined, {numeric: true}));

    this.files.set(sorted.map(f => ({
      path: f.path,
      fileName: f.fileName,
      volumeMarker: f.volumeMarker,
      chapterMarker: f.chapterMarker,
      bookIndex: f.matchedBookIndex === null ? '' : String(f.matchedBookIndex),
    })));
  }

  protected bookLabel(book: StagedUploadBook): string {
    const volume = book.volumeMarker
      ? `${this.transloco.translate('upload-mapping-modal.volume-short')} ${book.volumeMarker}` : '';
    const chapter = book.chapterMarker
      ? `${this.transloco.translate('upload-mapping-modal.chapter-short')} ${book.chapterMarker}` : '';

    return [volume, chapter, book.title].filter(Boolean).join(' - ');
  }

  protected onBookChange(index: number, bookIndex: string) {
    const book = bookIndex === '' ? null : this.books()[Number(bookIndex)];

    this.updateFile(index, {
      bookIndex,
      ...(book && {volumeMarker: book.volumeMarker, chapterMarker: book.chapterMarker}),
    });
  }

  protected onMarkersChange(index: number, markers: Partial<Pick<MappedFile, 'volumeMarker' | 'chapterMarker'>>) {
    const {volumeMarker, chapterMarker} = {...this.files()[index], ...markers};

    this.updateFile(index, {...markers, bookIndex: this.findBook(volumeMarker.trim(), chapterMarker.trim())});
  }

  private updateFile(index: number, changes: Partial<MappedFile>) {
    this.files.update(files => files.map((file, i) => i === index ? {...file, ...changes} : file));
  }

  private findBook(volume: string, chapter: string): string {
    const books = this.books();
    if (!volume && !chapter) {
      return books.length === 1 && !books[0].volumeMarker && !books[0].chapterMarker ? '0' : '';
    }

    const exact = books.findIndex(b => b.volumeMarker === volume && b.chapterMarker === chapter);
    if (exact !== -1) return String(exact);

    if (!volume) return '';

    const volumeOnly = books
      .map((b, idx) => ({b, idx}))
      .filter(({b}) => b.volumeMarker === volume && (!chapter || !b.chapterMarker));

    return volumeOnly.length === 1 ? String(volumeOnly[0].idx) : '';
  }

  protected start() {
    const upload = this._upload();
    if (!upload || this.busy()) return;

    this.busy.set(true);
    const files = this.files().map(f => ({
      path: f.path,
      volumeMarker: f.volumeMarker.trim(),
      chapterMarker: f.chapterMarker.trim(),
    }));

    this.monitoredSeriesService.startUpload(upload.id, files).subscribe({
      next: () => this.modal.close(true),
      error: err => {
        this.busy.set(false);
        this.toastService.genericError(err?.error?.message ?? 'Unknown error');
      },
    });
  }

  protected cancel() {
    const upload = this._upload();
    if (!upload || this.busy()) return;

    this.busy.set(true);
    this.monitoredSeriesService.cancelUpload(upload.id).subscribe({
      next: () => this.modal.dismiss(),
      error: err => {
        this.busy.set(false);
        this.toastService.genericError(err?.error?.message ?? 'Unknown error');
      },
    });
  }
}
