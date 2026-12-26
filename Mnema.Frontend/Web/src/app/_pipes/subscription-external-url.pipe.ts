import {Pipe, PipeTransform} from '@angular/core';
import {Provider} from "@mnema/_models/downloads/page";

@Pipe({
  name: 'subscriptionExternalUrl',
  standalone: true
})
export class SubscriptionExternalUrlPipe implements PipeTransform {

  transform(contentId: string, provider: Provider): string | null {
    switch (provider) {
      case Provider.Mangadex:
        return "https://mangadex.org/title/" + contentId;
      case Provider.Webtoons:
        return "https://www.webtoons.com/" + contentId;
      case Provider.Dynasty:
        return "https://dynasty-scans.com/" + contentId;
      case Provider.Bato:
        return "https://jto.to/title/" + contentId;
      case Provider.Weebdex:
        return "https://weebdex.org/title/" + contentId;
      case Provider.Comix:
        return "https://comix.to/title/" + contentId;
      case Provider.Kagane:
        return "https://kagane.to/series/" + contentId;
      case Provider.Nyaa:
        return "https://nyaa.si/?f=0&c=0_0&q=" + contentId;
      case Provider.AthreaScans:
        return "https://athreascans.com/manga/" + contentId;
      case Provider.MadoKami:
        return "https://manga.madokami.al/" + contentId.replace(/^\/+/, '');
      case Provider.TopManhuaFan:
        return "https://www.topmanhua.fan/" + contentId.replace(/^\/+/, '');
      case Provider.Manhwaus:
        return "https://manhwaus.net/" + contentId.replace(/^\/+/, '');
      case Provider.TappyToon:
        return "https://www.tappytoon.com/en/book/" + contentId;
      default:
        return null;
    }
  }

}
