import {inject, Injectable} from '@angular/core';
import {HttpClient, HttpParams} from "@angular/common/http";
import {environment} from "@env/environment";
import {PagedList} from "@mnema/_models/common/paged-list";
import {Series} from "@mnema/_models/monitored-series/series";
import {ModalService} from "@mnema/_services/modal.service";
import {from, Observable, switchMap} from "rxjs";
import {MetadataProvider, MetadataKind, MetadataSearchResult, MangabakaCollection, MetadataStatus} from "@mnema/_models/monitored-series/metadata";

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
    // Loaded lazily: the modal (and its pipe) import this file, a static import here makes a cycle
    // that can leave the modal's dependencies undefined at runtime (NG0919)
    return from(import("@mnema/features/monitored-series/_components/metadata-search-modal/metadata-search-modal.component")).pipe(
      switchMap(({MetadataSearchModalComponent}) => {
        const [modal, component] = this.modalService.open(MetadataSearchModalComponent, {size: 'lg', centered: true});
        component.provider.set(provider);
        component.query.set(query);

        return this.modalService.onClose$<string>(modal);
      }),
    );
  }

  getCollections(externalId: string) {
    const httpParams = new HttpParams().set('externalId', externalId);

    return this.httpClient.get<MangabakaCollection[]>(this.baseUrl + `/mangabaka-collections`, {
      params: httpParams,
    });
  }

}
