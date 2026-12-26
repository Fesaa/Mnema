import {Pipe, PipeTransform} from '@angular/core';
import {Provider} from "@mnema/_models/downloads/page";
import {translate} from "@jsverse/transloco";

@Pipe({
  name: 'providerName'
})
export class ProviderNamePipe implements PipeTransform {

  transform(value: Provider): string {
    switch (value) {
      case Provider.NYAA:
        return translate('pipes.provider-name-pipe.Nyaa');
      case Provider.MANGADEX:
        return translate('pipes.provider-name-pipe.Mangadex');
      case Provider.DYNASTY:
        return translate('pipes.provider-name-pipe.Dynasty');
      case Provider.WEBTOON:
        return translate('pipes.provider-name-pipe.Webtoons');
      case Provider.BATO:
        return translate('pipes.provider-name-pipe.Bato');
      case Provider.WEEBDEX:
        return "Weebdex"
      case Provider.COMIX:
        return "Comix"
      case Provider.KAGANE:
        return "Kagane"
      case Provider.Madokami:
        return "Madokami"
      case Provider.AthreaScans:
        return "Athrea Scans"
      case Provider.GenericFile:
        return "File"
      case Provider.TopManhuaFan:
        return "TopManhuaFan"
      case Provider.Manwhaus:
        return "Manwha us"
      case Provider.TappyToon:
        return "TappyToon"
      default:
        return "Unknown";
    }
  }

}
