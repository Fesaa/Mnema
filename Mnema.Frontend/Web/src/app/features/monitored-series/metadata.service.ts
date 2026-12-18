import type {ContentFormat} from "@mnema/features/monitored-series/monitored-series.service";
import {inject, Injectable} from '@angular/core';
import {HttpClient, HttpParams} from "@angular/common/http";
import {environment} from "@env/environment";
import {PagedList} from "../../_models/paged-list";
import {Series} from "../../page/_components/series-info/_types";
import {ModalService} from "@mnema/_services/modal.service";
import {Observable} from "rxjs";
import {
  MetadataSearchModalComponent
} from "@mnema/features/monitored-series/_components/metadata-search-modal/metadata-search-modal.component";

export enum MetadataProvider {
  Hardcover = 0,
  Mangabaka = 1,
  Upstream = 3,
}

export enum MetadataKind {
  Series = 0,
  Book = 1,
}

export interface SeriesReference {
  id: string;
  title: string;
  position?: number | null;
}

export const MetadataProviders = [MetadataProvider.Hardcover, MetadataProvider.Mangabaka, MetadataProvider.Upstream];

export interface MetadataSearchResult extends Series {
  monitoredSeriesId: string[];
  contentFormat?: ContentFormat | null;
  knownVolumes?: number | null;
  knownChapters?: number | null;
  kind?: MetadataKind;
  partOfSeries?: SeriesReference | null;
}

export interface MangabakaCollection {
  id: string;
  seriesId: number;
  title?: string;
  type?: string;
  medium?: string;
  countMain: number;
  countExtra: number;
  countOther: number;
  languageIso?: string;
  publisherName?: string;
}

export interface MetadataStatus {
  mangabakaReady: boolean;
  hardcoverConfigured: boolean;
}

@Injectable({
  providedIn: 'root',
})
export class MetadataService {

  private readonly httpClient = inject(HttpClient);
  private readonly modalService = inject(ModalService);
  private readonly baseUrl = environment.apiUrl + "Metadata";

  status() {
    return this.httpClient.get<MetadataStatus>(this.baseUrl + '/status');
  }

  search(provider: MetadataProvider, query: string, pageNumber: number, pageSize: number, kind = MetadataKind.Series) {
    const httpParams = new HttpParams()
      .set('pageNumber', pageNumber)
      .set('pageSize', pageSize)
      .set('query', query)
      .set('provider', provider)
      .set('kind', kind);


    return this.httpClient.get<PagedList<MetadataSearchResult>>(this.baseUrl + `/search`, {
      params: httpParams,
    });
  }

  /**
   * Lets the user search a provider, or enter an id themselves. Emits the id of the chosen series, and
   * completes without emitting if the user cancels
   */
  pickSeries(provider: MetadataProvider, query: string): Observable<string> {
    const [modal, component] = this.modalService.open(MetadataSearchModalComponent, {size: 'lg', centered: true});
    component.provider.set(provider);
    component.query.set(query);

    return this.modalService.onClose$<string>(modal);
  }

  getCollections(externalId: string) {
    const httpParams = new HttpParams().set('externalId', externalId);

    return this.httpClient.get<MangabakaCollection[]>(this.baseUrl + `/mangabaka-collections`, {
      params: httpParams,
    });
  }

}
