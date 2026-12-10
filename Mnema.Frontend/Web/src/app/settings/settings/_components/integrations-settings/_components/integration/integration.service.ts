import {inject, Injectable} from '@angular/core';
import {MetadataBag} from "../../../../../../_models/search";
import {HttpClient} from "@angular/common/http";
import {environment} from "@env/environment";
import {PagedList} from "../../../../../../_models/paged-list";
import {FormDefinition} from "../../../../../../generic-form/form";

export interface Integration {
  id: string;
  name: string;
  isFailed: boolean;
  failedAt: Date;
  type: IntegrationType,
  metadata: MetadataBag,
}

export enum IntegrationType {
  QBitTorrent = 0,
  Madokami = 1,
  Kavita = 2,
}

@Injectable({
  providedIn: 'root',
})
export class IntegrationService {

  private readonly httpClient = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl;

  getIntegrations(pageNumber: number, pageSize: number) {
    return this.httpClient.get<PagedList<Integration>>(this.baseUrl + `Integration?pageNumber=${pageNumber}&pageSize=${pageSize}`);
  }

  isConfigured(type: IntegrationType) {
    return this.httpClient.get<boolean>(this.baseUrl + `Integration/is-configured?type=${type}`);
  }

  isLocked(type: IntegrationType) {
    return this.httpClient.get<boolean>(this.baseUrl + `Integration/is-locked?type=${type}`);
  }

  getFreeTypes() {
    return this.httpClient.get<IntegrationType[]>(this.baseUrl + 'Integration/available-types')
  }

  getForm(type: IntegrationType) {
    return this.httpClient.get<FormDefinition>(this.baseUrl + `Integration/form?type=${type}`);
  }

  updateIntegration(integration: Integration) {
    return this.httpClient.post(this.baseUrl + `Integration`, integration);
  }

  deleteIntegration(id: string) {
    return this.httpClient.delete(this.baseUrl + `Integration/${id}`);
  }

  releaseLock(id: string) {
    return this.httpClient.delete(this.baseUrl + `Integration/${id}/failed-lock`);
  }


}
