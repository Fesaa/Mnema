import {ChangeDetectionStrategy, Component, computed, inject, model, OnInit, signal} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbActiveModal} from '@ng-bootstrap/ng-bootstrap';
import {
  MonitoredSeriesService
} from '@mnema/features/monitored-series/monitored-series.service';
import {ToastService} from '@mnema/_services/toast.service';
import {Tracker} from '@mnema/shared/data-structures/tracker';
import {catchError, finalize, of, tap} from 'rxjs';
import {MonitoredSeries, RenameFile} from "@mnema/_models/monitored-series/monitored-series";

@Component({
  selector: 'app-rename-files-modal',
  imports: [TranslocoDirective],
  templateUrl: './rename-files-modal.component.html',
  styleUrl: './rename-files-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class RenameFilesModalComponent implements OnInit {

  private readonly modal = inject(NgbActiveModal);
  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly toastService = inject(ToastService);

  series = model.required<MonitoredSeries>();

  protected readonly loading = signal(true);
  protected readonly renaming = signal(false);
  protected readonly files = signal<RenameFile[]>([]);
  protected readonly selected = new Tracker<RenameFile, string>(file => file.currentPath);

  protected readonly allSelected = computed(() =>
    this.files().length > 0 && this.selected.count() === this.files().length);

  ngOnInit(): void {
    this.monitoredSeriesService.renamePreview(this.series().id).pipe(
      tap(files => {
        this.files.set(files);
        this.selected.addAll(files);
      }),
      catchError(() => of([])),
      finalize(() => this.loading.set(false)),
    ).subscribe();
  }

  protected fileName(path: string): string {
    const idx = Math.max(path.lastIndexOf('/'), path.lastIndexOf('\\'));
    return idx >= 0 ? path.substring(idx + 1) : path;
  }

  protected directory(path: string): string {
    const idx = Math.max(path.lastIndexOf('/'), path.lastIndexOf('\\'));
    return idx >= 0 ? path.substring(0, idx) : '';
  }

  protected toggleAll() {
    if (this.allSelected()) {
      this.selected.reset();
    } else {
      this.selected.addAll(this.files());
    }
  }

  close() {
    this.modal.dismiss();
  }

  rename() {
    const paths = this.selected.ids();
    if (paths.length === 0) return;

    this.renaming.set(true);
    this.monitoredSeriesService.rename(this.series().id, paths).pipe(
      tap(result => {
        if (result.errors.length > 0) {
          this.toastService.warningLoco('series.rename-modal.toasts.partial',
            {renamed: result.renamed, failed: result.errors.length},
            {errors: result.errors.join('\n')});
        } else {
          this.toastService.successLoco('series.rename-modal.toasts.success', {count: result.renamed});
        }

        this.modal.close(result);
      }),
      catchError(err => {
        this.toastService.errorLoco('series.rename-modal.toasts.error', {}, {msg: err.error?.message ?? ''});
        return of(null);
      }),
      finalize(() => this.renaming.set(false)),
    ).subscribe();
  }

}
