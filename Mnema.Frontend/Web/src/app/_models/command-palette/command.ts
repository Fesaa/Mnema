import {Provider} from '@mnema/_models/downloads/page';
import {Observable} from 'rxjs';

export interface CommandItem {
  id: string;
  title: string;
  subtitle?: string;
  icon: string;
  provider?: Provider;
  coverUrl?: string;
  run: () => void;
}

export interface CommandGroup {
  key: string;
  title: string;
  order: number;
  items: CommandItem[];
}

export interface CommandSource {
  key: string;
  minQueryLength: number;
  debounceMs: number;
  onlyWhenEmpty: boolean;
  search(query: string): Observable<CommandGroup[]>;
  /** Groups shown while the query is empty */
  defaultGroups?(): CommandGroup[];
}
