import {Pipe, PipeTransform} from '@angular/core';
import {Provider} from "@mnema/_models/downloads/page";
import {translate} from "@jsverse/transloco";

@Pipe({
  name: 'providerName'
})
export class ProviderNamePipe implements PipeTransform {

  transform(value: Provider): string {
    return translate(`pipes.provider-name-pipe.${Provider[value]}`);
  }

}
