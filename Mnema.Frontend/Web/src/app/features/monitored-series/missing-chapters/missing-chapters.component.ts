import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {DatePipe} from '@angular/common';
import {MonitoredSeriesService} from "@mnema/features/monitored-series/monitored-series.service";
import {ItemListComponent} from "@mnema/shared/_component/item-list/item-list.component";
import {TranslocoModule} from "@jsverse/transloco";
import {RouterLink} from "@angular/router";

import {ImageComponent} from "@mnema/shared/_component/image/image.component";
import {MonitoredChapter} from "@mnema/_models/monitored-series/monitored-series";

@Component({
  selector: 'app-missing-chapters',
  standalone: true,
  imports: [
    ImageComponent,
    DatePipe,
    TranslocoModule,
    ItemListComponent,
    RouterLink
  ],
  templateUrl: './missing-chapters.component.html',
  styleUrl: './missing-chapters.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MissingChaptersComponent {
  private readonly monitoredSeriesService = inject(MonitoredSeriesService);

  pageLoader = (pageNumber: number, pageSize: number) => {
    return this.monitoredSeriesService.missingChapters(pageNumber, pageSize);
  }

  trackBy(index: number, item: MonitoredChapter): string {
    return item.id;
  }
}
