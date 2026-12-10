import {ChangeDetectionStrategy, Component, inject, signal} from '@angular/core';
import {RouterLink, RouterLinkActive, RouterOutlet} from "@angular/router";
import {TranslocoDirective} from "@jsverse/transloco";
import {MonitoredSeriesService} from "@mnema/features/monitored-series/monitored-series.service";
import {PageService} from "@mnema/_services/page.service";
import {MetadataProvider} from "@mnema/features/monitored-series/metadata.service";

@Component({
  selector: 'app-downloads',
  imports: [
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    TranslocoDirective,
  ],
  templateUrl: './downloads.component.html',
  styleUrl: './downloads.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DownloadsComponent {

  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  protected readonly pages = inject(PageService).pages;

  protected readonly MetadataProvider = MetadataProvider;
  protected readonly noMonitoredSeries = signal(false);

  constructor() {
    this.monitoredSeriesService.any().subscribe({
      next: any => this.noMonitoredSeries.set(!any),
    });
  }
}
