import {inject, Injectable} from '@angular/core';
import {environment} from "@env/environment";
import {HttpClient} from "@angular/common/http";
import {PagedList} from "@mnema/_models/common/paged-list";
import {Provider} from "@mnema/_models/downloads/page";
import {MetadataBag} from "@mnema/_models/downloads/search";
import {ProviderSettings} from "@mnema/_models/settings/provider-settings";

@Injectable({
  providedIn: 'root',
})
export class ProviderSettingsService {

  private readonly httpClient = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl + 'ProviderSettings';

  getAll(pageNumber: number, pageSize: number) {
    return this.httpClient.get<PagedList<ProviderSettings>>(this.baseUrl + `/all?pageNumber=${pageNumber}&pageSize=${pageSize}`);
  }

  get(provider: Provider) {
    return this.httpClient.get<MetadataBag>(this.baseUrl + `?provider=${provider}`);
  }

  update(provider: Provider, metadata: MetadataBag) {
    return this.httpClient.post(this.baseUrl + `?provider=${provider}`, metadata);
  }


}
