import {inject, Injectable} from '@angular/core';
import {environment} from "@env/environment";
import {HttpClient} from "@angular/common/http";
import {PagedList} from "@mnema/_models/common/paged-list";
import {
  ChapterPurchase,
  ChapterPurchaseState,
  ChapterPurchaseStateCount
} from "@mnema/_models/dashboard/chapter-purchase";

@Injectable({
  providedIn: 'root',
})
export class ChapterPurchasesService {

  private readonly httpClient = inject(HttpClient);
  private readonly apiUrl = environment.apiUrl;

  getPurchases(pageNumber: number, pageSize: number, query: string, state: ChapterPurchaseState | null) {
    return this.httpClient.get<PagedList<ChapterPurchase>>(`${this.apiUrl}ChapterPurchases`, {
      params: {pageNumber, pageSize, query, ...(state === null ? {} : {state})}
    });
  }

  getStateCounts(query: string) {
    return this.httpClient.get<ChapterPurchaseStateCount[]>(`${this.apiUrl}ChapterPurchases/state-counts`, {params: {query}});
  }

}
