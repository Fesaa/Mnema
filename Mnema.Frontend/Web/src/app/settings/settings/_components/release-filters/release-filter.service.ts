import {inject, Injectable} from '@angular/core';
import {environment} from "@env/environment";
import {HttpClient, HttpParams} from "@angular/common/http";
import {Observable} from "rxjs";
import {PagedList} from "@mnema/_models/paged-list";
import {Provider} from "@mnema/_models/page";
import {
  ReleaseDecision,
  ReleaseFilterFieldInfo,
  ReleaseFilterRule,
  ReleaseFilterRulePatch
} from "@mnema/_models/release-filter";

@Injectable({
  providedIn: 'root',
})
export class ReleaseFilterService {

  baseUrl = environment.apiUrl + 'ReleaseFilter/';

  private readonly httpClient = inject(HttpClient);

  all(pageNumber: number, pageSize: number): Observable<PagedList<ReleaseFilterRule>> {
    return this.httpClient.get<PagedList<ReleaseFilterRule>>(this.baseUrl + `?pageNumber=${pageNumber}&pageSize=${pageSize}`);
  }

  get(id: string): Observable<ReleaseFilterRule> {
    return this.httpClient.get<ReleaseFilterRule>(this.baseUrl + id);
  }

  create(rule: ReleaseFilterRule): Observable<ReleaseFilterRule> {
    return this.httpClient.post<ReleaseFilterRule>(this.baseUrl, rule);
  }

  update(id: string, rule: ReleaseFilterRule) {
    return this.httpClient.put(this.baseUrl + id, rule);
  }

  patch(id: string, patch: ReleaseFilterRulePatch) {
    return this.httpClient.patch(this.baseUrl + id, patch);
  }

  delete(id: string) {
    return this.httpClient.delete(this.baseUrl + id);
  }

  fields(): Observable<ReleaseFilterFieldInfo[]> {
    return this.httpClient.get<ReleaseFilterFieldInfo[]>(this.baseUrl + 'fields');
  }

  decisions(provider: Provider, releaseId: string): Observable<ReleaseDecision[]> {
    const params = new HttpParams()
      .set('provider', provider)
      .set('releaseId', releaseId);
    return this.httpClient.get<ReleaseDecision[]>(this.baseUrl + 'decisions', {params});
  }
}
