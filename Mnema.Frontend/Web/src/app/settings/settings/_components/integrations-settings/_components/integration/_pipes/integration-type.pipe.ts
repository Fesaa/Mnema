import {Pipe, PipeTransform} from '@angular/core';
import {translate} from "@jsverse/transloco";
import {IntegrationType} from "@mnema/_models/integrations/integration";

@Pipe({
  name: 'integrationType',
})
export class IntegrationTypePipe implements PipeTransform {

  transform(value: IntegrationType): string {
    switch (value) {
      case IntegrationType.QBitTorrent:
        return translate('pipes.integration-type-pipe.QBittorrent');
      case IntegrationType.Madokami:
        return "Madokami"
      case IntegrationType.Kavita:
        return translate('pipes.integration-type-pipe.kavita');
    }
  }

}
