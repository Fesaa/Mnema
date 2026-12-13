import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from "@jsverse/transloco";
import {PublicationStatus} from "@mnema/page/_components/series-info/_types";

@Pipe({
  name: 'publicationStatus',
})
export class PublicationStatusPipe implements PipeTransform {

  private readonly transLoco = inject(TranslocoService);

  transform(value: PublicationStatus | null | undefined): string {
    switch (value) {
      case PublicationStatus.Ongoing:
        return this.transLoco.translate('pipes.publication-status-pipe.ongoing');
      case PublicationStatus.Completed:
        return this.transLoco.translate('pipes.publication-status-pipe.completed');
      case PublicationStatus.Paused:
        return this.transLoco.translate('pipes.publication-status-pipe.paused');
      case PublicationStatus.Cancelled:
        return this.transLoco.translate('pipes.publication-status-pipe.cancelled');
      case PublicationStatus.Unknown:
      default:
        return this.transLoco.translate('pipes.publication-status-pipe.unknown');
    }
  }

}
