import {Pipe, PipeTransform} from '@angular/core';
import {MonitoredChapterStatus} from "@mnema/_models/monitored-series/monitored-series";

@Pipe({
  name: 'monitoredChapterStatus',
  standalone: true
})
export class MonitoredChapterStatusPipe implements PipeTransform {

  transform(value: MonitoredChapterStatus): string {
    switch (value) {
      case MonitoredChapterStatus.NotMonitored:
        return 'Ignored';
      case MonitoredChapterStatus.Missing:
        return 'Missing';
      case MonitoredChapterStatus.Upcoming:
        return 'Upcoming';
      case MonitoredChapterStatus.Importing:
        return 'Importing';
      case MonitoredChapterStatus.Available:
        return 'Available';
      case MonitoredChapterStatus.Locked:
        return 'Locked';
      default:
        return 'Unknown';
    }
  }

}
