import {inject, Injectable} from '@angular/core';
import {HttpClient} from "@angular/common/http";
import {environment} from "../../../../environments/environment";
import {Provider} from "@mnema/_models/downloads/page";
import {Series} from "@mnema/_models/monitored-series/series";

@Injectable({
  providedIn: 'root',
})
export class SeriesService {

  private readonly httpClient = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl;

  public getSeriesInfo(provider: Provider, id: string) {
    return this.httpClient.get<Series>(this.baseUrl + `Content/series-info?provider=${provider}&id=${id}`);
  }

}
