import {ResolveFn} from '@angular/router';
import {inject} from "@angular/core";
import {MonitoredSeriesService} from "@mnema/features/monitored-series/monitored-series.service";
import {MonitoredSeries} from "@mnema/_models/monitored-series/monitored-series";

export const monitoredSeriesResolver: ResolveFn<MonitoredSeries> = (route, state) => {
  const service = inject(MonitoredSeriesService);

  return service.get(route.paramMap.get('id')!);
};
