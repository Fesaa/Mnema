import {ChangeDetectionStrategy, Component, computed, inject, model, OnInit, signal} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbActiveModal} from '@ng-bootstrap/ng-bootstrap';
import {finalize} from 'rxjs';
import {MonitoredSeriesService, SEARCH_TITLES_KEY} from '@mnema/features/monitored-series/monitored-series.service';
import {MonitoredSeries} from '@mnema/_models/monitored-series/monitored-series';
import {SettingsService} from '@mnema/_services/settings.service';
import {PillInputComponent} from '@mnema/shared/form/pill-input/pill-input.component';

/** Closes with true once the search has been queued */
@Component({
  selector: 'app-auto-search-modal',
  imports: [TranslocoDirective, PillInputComponent],
  templateUrl: './auto-search-modal.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AutoSearchModalComponent implements OnInit {

  private readonly modal = inject(NgbActiveModal);
  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly settingsService = inject(SettingsService);

  series = model.required<MonitoredSeries>();

  protected readonly titles = signal<string[]>([]);
  protected readonly searching = signal(false);
  protected readonly showEmptyError = signal(false);

  protected readonly presets = computed(() => {
    const selected = new Set(this.titles());

    return (this.settingsService.config()?.searchPresets ?? []).map(preset => ({
      ...preset,
      active: preset.titles.every(title => selected.has(title)),
    }));
  });

  ngOnInit() {
    // Only loaded on startup, and thus missing right after logging in
    if (!this.settingsService.config()) {
      this.settingsService.getConfig().subscribe();
    }
  }

  protected togglePreset(preset: {titles: string[], active: boolean}) {
    this.titles.update(titles => preset.active
      ? titles.filter(title => !preset.titles.includes(title))
      : [...new Set([...titles, ...preset.titles])]);
  }

  protected close() {
    this.modal.dismiss();
  }

  protected search() {
    if (this.searching()) return;

    if (this.titles().length === 0) {
      this.showEmptyError.set(true);
      return;
    }

    this.searching.set(true);
    this.monitoredSeriesService.autoSearch(this.series().id, {[SEARCH_TITLES_KEY]: this.titles()}).pipe(
      finalize(() => this.searching.set(false)),
    ).subscribe({
      next: () => this.modal.close(true),
      // The interceptor shows the message
      error: () => {},
    });
  }
}
