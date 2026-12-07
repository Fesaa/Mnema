import {Routes} from "@angular/router";
import {NotificationsComponent} from "../notifications/notifications.component";
import {ActiveDownloadsComponent} from "../dashboard/active-downloads/active-downloads.component";
import {DownloadsComponent} from "@mnema/dashboard/downloads/downloads.component";
import {ReleaseHistoryComponent} from "@mnema/dashboard/release-history/release-history.component";
import {
  MonitoredSeriesManagerComponent
} from "@mnema/features/monitored-series/manager/monitored-series-manager.component";
import {SeriesSearchComponent} from "@mnema/features/monitored-series/series-search/series-search.component";
import {MonitoredSeriesComponent} from "@mnema/features/monitored-series/monitored-series/monitored-series.component";
import {monitoredSeriesResolver} from "@mnema/features/monitored-series/monitored-series/monitored-series.resolver";
import {MissingChaptersComponent} from "@mnema/features/monitored-series/missing-chapters/missing-chapters.component";
import {DroppedContentComponent} from "@mnema/features/dropped-content/dropped-content/dropped-content.component";

export const routes: Routes = [
  {
    path: 'monitored-series',
    component: MonitoredSeriesManagerComponent,
  },
  {
    path: 'monitored-series-detail/:id',
    component: MonitoredSeriesComponent,
    resolve: {
      series: monitoredSeriesResolver
    }
  },
  {
    path: 'series-search',
    component: SeriesSearchComponent,
  },
  {
    path: 'notifications',
    component: NotificationsComponent
  },
  {
    path: 'active-downloads',
    component: DownloadsComponent,
    children: [
      {path: '', component: ActiveDownloadsComponent},
      {path: 'history', component: ReleaseHistoryComponent},
    ]
  },
  {
    path: 'missing-chapters',
    component: MissingChaptersComponent,
  },
  {
    path: 'dropped-content',
    component: DroppedContentComponent
  }
]
