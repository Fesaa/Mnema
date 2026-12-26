import {Pipe, PipeTransform} from '@angular/core';
import {ConnectionEvent} from "../connection.service";
import {translate} from "@jsverse/transloco";

@Pipe({
  name: 'ConnectionEvent',
  standalone: true
})
export class ConnectionEventPipe implements PipeTransform {

  transform(event: ConnectionEvent): string {
    switch (event) {
      case ConnectionEvent.TooManyForAutomatedDownload:
        return translate('pipes.external-connections-event-types-pipe.TooManyForAutomatedDownload');
      case ConnectionEvent.IntegrationEvents:
        return translate('pipes.external-connections-event-types-pipe.IntegrationEvents');
      case ConnectionEvent.GenericDownloadInfo:
        return translate('pipes.external-connections-event-types-pipe.GenericDownloadInfo');
      case ConnectionEvent.SubscriptionExhausted:
        return translate('pipes.external-connections-event-types-pipe.SubscriptionExhausted');
      case ConnectionEvent.SeriesMonitored:
        return translate('pipes.external-connections-event-types-pipe.SeriesMonitored');
      case ConnectionEvent.SeriesUnmonitored:
        return translate('pipes.external-connections-event-types-pipe.SeriesUnmonitored');
      case ConnectionEvent.DownloadStarted:
        return translate('pipes.external-connections-event-types-pipe.DownloadStarted');
      case ConnectionEvent.DownloadFinished:
        return translate('pipes.external-connections-event-types-pipe.DownloadFinished');
      case ConnectionEvent.DownloadFailure:
        return translate('pipes.external-connections-event-types-pipe.DownloadFailure');
      case ConnectionEvent.Exception:
        return translate('pipes.external-connections-event-types-pipe.Exception');
      case ConnectionEvent.ProviderSettingEvents:
        return translate('pipes.external-connections-event-types-pipe.ProviderSettingEvents');
      case ConnectionEvent.ChaptersPurchased:
        return translate('pipes.external-connections-event-types-pipe.ChaptersPurchased');
      case ConnectionEvent.ChaptersNotPurchased:
        return translate('pipes.external-connections-event-types-pipe.ChaptersNotPurchased');
      default:
        return 'Unknown';
    }
  }
}
