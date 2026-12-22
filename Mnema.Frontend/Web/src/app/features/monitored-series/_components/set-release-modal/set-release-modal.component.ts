import {ChangeDetectionStrategy, Component, computed, inject, model, OnInit, signal} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbActiveModal} from '@ng-bootstrap/ng-bootstrap';
import {finalize} from 'rxjs';
import {MonitoredSeriesService} from '@mnema/features/monitored-series/monitored-series.service';
import {MonitoredSeries} from '@mnema/_models/monitored-series/monitored-series';
import {ToastService} from '@mnema/_services/toast.service';
import {Tracker} from '@mnema/shared/data-structures/tracker';

/** A file can have several chapters */
type SeriesFile = {
  path: string;
  name: string;
  releaseTitle?: string;
  chapterIds: string[];
};

@Component({
  selector: 'app-set-release-modal',
  imports: [TranslocoDirective],
  templateUrl: './set-release-modal.component.html',
  styleUrl: './set-release-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SetReleaseModalComponent implements OnInit {

  private readonly modal = inject(NgbActiveModal);
  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly toastService = inject(ToastService);

  series = model.required<MonitoredSeries>();

  protected readonly releaseName = signal('');
  protected readonly onlyUnknown = signal(true);
  protected readonly saving = signal(false);
  protected readonly selected = new Tracker<SeriesFile, string>(file => file.path);

  protected readonly files = computed(() => {
    const files = new Map<string, SeriesFile>();

    for (const {id, filePath, releaseTitle} of this.series().chapters) {
      if (!filePath) continue;

      const file = files.get(filePath);
      if (file) {
        file.chapterIds.push(id);
        file.releaseTitle ??= releaseTitle;
      } else {
        files.set(filePath, {path: filePath, name: this.fileName(filePath), releaseTitle, chapterIds: [id]});
      }
    }

    return [...files.values()];
  });
  protected readonly visibleFiles = computed(() => this.onlyUnknown()
    ? this.files().filter(file => !file.releaseTitle)
    : this.files());

  protected readonly allSelected = computed(() =>
    this.visibleFiles().length > 0 && this.selected.count() === this.visibleFiles().length);
  protected readonly canSave = computed(() =>
    !this.saving() && this.selected.count() > 0 && this.releaseName().trim() !== '');

  ngOnInit() {
    this.selected.addAll(this.visibleFiles());
  }

  protected toggleAll() {
    if (this.allSelected()) {
      this.selected.reset();
    } else {
      this.selected.addAll(this.visibleFiles());
    }
  }

  protected toggleOnlyUnknown() {
    this.onlyUnknown.update(onlyUnknown => !onlyUnknown);

    // Never change a file that isn't shown
    if (this.onlyUnknown()) {
      this.selected.removeAll(this.files().filter(file => file.releaseTitle));
    }
  }

  protected close() {
    this.modal.dismiss();
  }

  protected save() {
    if (!this.canSave()) return;

    const files = this.selected.items();

    this.saving.set(true);
    this.monitoredSeriesService.setOrigin(this.series().id, files.flatMap(file => file.chapterIds), this.releaseName().trim()).pipe(
      finalize(() => this.saving.set(false)),
    ).subscribe({
      next: () => {
        this.toastService.successLoco('series.set-release-modal.toasts.success', {}, {count: files.length});
        this.modal.close(true);
      },
      // The interceptor shows the message
      error: () => {},
    });
  }

  private fileName(path: string) {
    return path.substring(Math.max(path.lastIndexOf('/'), path.lastIndexOf('\\')) + 1);
  }
}
