import {Pipe, PipeTransform} from '@angular/core';
import {PublicationStatus} from "@mnema/_models/monitored-series/series";

/**
 * The Font Awesome icon of a publication status
 */
@Pipe({
  name: 'publicationStatusIcon',
})
export class PublicationStatusIconPipe implements PipeTransform {

  transform(value: PublicationStatus | null | undefined): string {
    switch (value) {
      case PublicationStatus.Ongoing:
        return 'fa-clock';
      case PublicationStatus.Completed:
        return 'fa-circle-check';
      case PublicationStatus.Paused:
        return 'fa-circle-pause';
      case PublicationStatus.Cancelled:
        return 'fa-ban';
      default:
        return 'fa-circle-question';
    }
  }

}
