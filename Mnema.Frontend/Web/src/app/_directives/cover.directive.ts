import {Directive, input} from '@angular/core';
import {environment} from "@env/environment";

export function resolveCoverUrl(url: string | null | undefined): string | null {
  if (!url) return null;

  if (/^(https?:|data:|blob:|\/)/i.test(url)) return url;

  if (url.startsWith('api/')) return environment.apiUrl + url.slice('api/'.length);
  if (url.startsWith('proxy/')) return environment.apiUrl + url;

  return url;
}

/**
 * Usage: `<img [appCover]="coverUrl" alt="..." class="...">`, replaces `[src]`
 */
@Directive({
  selector: 'img[appCover]',
  standalone: true,
  host: {
    '[attr.src]': 'resolved()',
  },
})
export class CoverDirective {
  readonly appCover = input<string | null | undefined>();

  protected resolved() {
    return resolveCoverUrl(this.appCover());
  }
}
