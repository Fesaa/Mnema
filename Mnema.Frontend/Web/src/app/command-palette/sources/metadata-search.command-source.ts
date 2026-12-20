import {inject, Injectable} from '@angular/core';
import {Router} from '@angular/router';
import {translate} from '@jsverse/transloco';
import {Observable, of} from 'rxjs';
import {CommandGroup, CommandItem} from '@mnema/_models/command-palette/command';
import {MetadataProvider} from "@mnema/_models/monitored-series/metadata";
import {CommandSource} from "@mnema/_models/command-palette/command";

const GROUP_KEY = 'metadata-search';
const GROUP_ORDER = 900;

const PROVIDER_SEARCHES = [
  {provider: MetadataProvider.Mangabaka, labelKey: 'app.command-palette.search-metadata.mangabaka'},
  {provider: MetadataProvider.Hardcover, labelKey: 'app.command-palette.search-metadata.hardcover'},
];

@Injectable()
export class MetadataSearchCommandSource implements CommandSource {

  readonly key = GROUP_KEY;
  readonly minQueryLength = 1;
  readonly debounceMs = 0;
  readonly onlyWhenEmpty = true;

  private readonly router = inject(Router);

  search(query: string): Observable<CommandGroup[]> {
    const term = query.trim();
    if (term.length < this.minQueryLength) return of([]);

    const items: CommandItem[] = PROVIDER_SEARCHES.map(search => ({
      id: `${GROUP_KEY}:${search.provider}`,
      title: translate(search.labelKey),
      icon: 'fa fa-magnifying-glass',
      run: () => {
        this.router.navigate(['/series-search'], {
          queryParams: {query: term, provider: search.provider},
        }).catch(err => console.error(err));
      },
    }));

    return of([{
      key: GROUP_KEY,
      title: translate('app.button-groups.search.search-series'),
      order: GROUP_ORDER,
      items,
    }]);
  }
}
