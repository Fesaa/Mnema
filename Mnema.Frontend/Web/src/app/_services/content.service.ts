import {inject, Injectable} from '@angular/core';
import {environment} from "../../environments/environment";
import {HttpClient, HttpParams} from "@angular/common/http";
import {map, Observable, of, tap} from "rxjs";
import {InfoStat} from "@mnema/_models/downloads/stats";
import {DownloadRequest, SearchRequest, StopRequest} from "@mnema/_models/downloads/search";
import {SearchInfo} from "@mnema/_models/downloads/Info";
import {ListContentData, Message, MessageType} from "@mnema/_models/downloads/messages";
import {Provider} from "@mnema/_models/downloads/page";
import {PagedList} from "@mnema/_models/common/paged-list";
import {FormDefinition} from "@mnema/_models/generic-form/form";
import {ParsedSeriesUrl} from "@mnema/_models/downloads/parsed-series-url";
import {DownloadFiles} from "@mnema/_models/downloads/download-files";
import {UpdateDownloadFileMarkers} from "@mnema/_models/downloads/update-download-file-markers";

@Injectable({
  providedIn: 'root'
})
export class ContentService {

  private readonly httpClient = inject(HttpClient);
  private baseUrl = environment.apiUrl + "Content/";

  private _cachedForm?: FormDefinition;

  getForm() {
    if (this._cachedForm) {
      return of(this._cachedForm);
    }

    return this.httpClient.get<FormDefinition>(`${this.baseUrl}form`).pipe(
      tap(form => {
        if (environment.production) {
          this._cachedForm = form;
        }
      }),
    );
  }

  startDownload(provider: Provider, contentId: string) {
    return this.sendMessage<void, undefined>({
      provider: provider,
      contentId: contentId,
      type: MessageType.StartDownload,
    })
  }

  setFilter(provider: Provider, contentId: string, selectedContent: string[]) {
    return this.sendMessage<string[], undefined>({
      provider: provider,
      contentId: contentId,
      type: MessageType.SetToDownload,
      data: selectedContent,
    })
  }

  isConfigured(provider: Provider) {
    return this.httpClient.get<boolean>(this.baseUrl + `is-configured?provider=${provider}`);
  }

  listContent(provider: Provider, contentId: string): Observable<ListContentData[]> {
    return this.sendMessage<void, ListContentData[]>({
      provider: provider,
      contentId: contentId,
      type: MessageType.MessageListContent,
    }).pipe(map(list => list || []));
  }

  search(req: SearchRequest, pageNumber: number = 0, pageSize: number = 20) {
    return this.httpClient.post<PagedList<SearchInfo>>(this.baseUrl + `search?pageNumber=${pageNumber}&pageSize=${pageSize}`, req)
  }

  parseUrl(url: string) {
    const params = new HttpParams().set('url', url);
    return this.httpClient.get<ParsedSeriesUrl>(this.baseUrl + 'parse-url', {params});
  }

  download(req: DownloadRequest) {
    return this.httpClient.post(this.baseUrl + 'download', req);
  }

  stop(req: StopRequest) {
    return this.httpClient.post(this.baseUrl + 'stop', req)
  }

  infoStats() {
    return this.httpClient.get<InfoStat[]>(this.baseUrl + 'stats')
  }

  getDownloadFiles(provider: Provider, contentId: string) {
    const params = new HttpParams()
      .set('provider', provider)
      .set('contentId', contentId);

    return this.httpClient.get<DownloadFiles>(this.baseUrl + 'files', {params});
  }

  updateDownloadFileMarkers(provider: Provider, contentId: string, files: UpdateDownloadFileMarkers[]) {
    const params = new HttpParams()
      .set('provider', provider)
      .set('contentId', contentId);

    return this.httpClient.put<void>(this.baseUrl + 'files', files, {params});
  }

  private sendMessage<T, R>(msg: Message<T>): Observable<R | undefined> {
    return this.httpClient.post<Message<string>>(this.baseUrl + "message", msg).pipe(map(msg => {
      if (msg.data) {
        return JSON.parse(msg.data) as R;
      }

      return msg.data as R;
    }))
  }
}
