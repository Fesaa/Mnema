import {inject, Injectable} from '@angular/core';
import {environment} from "@env/environment";
import {HttpClient} from "@angular/common/http";
import {PagedList} from "@mnema/_models/common/paged-list";
import {AcquiredRelease, AcquisitionState, AcquisitionStateCount} from "@mnema/_models/dashboard/release";

@Injectable({
  providedIn: 'root',
})
export class ReleasesService {

  private readonly httpClient = inject(HttpClient);
  private readonly apiUrl = environment.apiUrl;

  getReleases(pageNumber: number, pageSize: number, query: string, state: AcquisitionState | null) {
    return this.httpClient.get<PagedList<AcquiredRelease>>(`${this.apiUrl}Releases/releases`, {
      params: {pageNumber, pageSize, query, ...(state === null ? {} : {state})}
    });
  }

  getStateCounts(query: string) {
    return this.httpClient.get<AcquisitionStateCount[]>(`${this.apiUrl}Releases/state-counts`, {params: {query}});
  }

  deleteRelease(id: string) {
    return this.httpClient.delete(`${this.apiUrl}Releases/${id}`);
  }

}
