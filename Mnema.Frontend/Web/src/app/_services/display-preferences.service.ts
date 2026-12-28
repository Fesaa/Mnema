import {Injectable} from '@angular/core';
import {localStorageSignal} from "@mnema/shared/signals";

@Injectable({
  providedIn: 'root'
})
export class DisplayPreferencesService {
  readonly infiniteScroll = localStorageSignal('infinite-scroll', false);
}
