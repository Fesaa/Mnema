import {inject, Service} from '@angular/core';
import {environment} from "@env/environment";
import {HttpClient, HttpParams} from "@angular/common/http";
import {
  ImportCandidate,
  ImportCandidateStatus,
  ImportRunError,
  ImportRun,
  ImportMatchConfidence,
  BulkImportOutcome,
  ImportOutcome,
  StartScanRequest,
  UpdateImportCandidate
} from "@mnema/features/import-runs/models";
import {FormDefinition} from "@mnema/generic-form/form";
import {IntegrationType} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/integration.service";
import {PagedList} from "@mnema/_models/paged-list";
import {MonitoredSeries} from "@mnema/features/monitored-series/monitored-series.service";

@Service()
export class ImportRunService {

  apiUrl = environment.apiUrl + 'ImportRun';
  private readonly httpClient = inject(HttpClient);

  startScan(req: StartScanRequest) {
    return this.httpClient.post(this.apiUrl + '/start-import-run', req);
  }

  getImportableIntegrations() {
    return this.httpClient.get<IntegrationType[]>(this.apiUrl + '/integrations');
  }

  getIntegrationImportForm(type: IntegrationType) {
    return this.httpClient.get<FormDefinition>(this.apiUrl + `/integration/${type}/form`);
  }

  startIntegrationImport(type: IntegrationType, metadata: Record<string, string[]>) {
    return this.httpClient.post(this.apiUrl + `/integration/${type}/start`, metadata);
  }

  autoAcceptExact(id: string) {
    return this.httpClient.post<BulkImportOutcome>(this.apiUrl + `/${id}/auto-accept-exact`, {});
  }

  rejectMany(ids: string[]) {
    return this.httpClient.post<BulkImportOutcome>(this.apiUrl + '/reject-many', {ids});
  }

  autoAcceptMany(ids: string[]) {
    return this.httpClient.post<BulkImportOutcome>(this.apiUrl + '/auto-accept-many', {ids});
  }

  getPagedScans(pageNumber: number, pageSize: number) {
    return this.httpClient.get<PagedList<ImportRun>>(this.apiUrl + `/paged?pageNumber=${pageNumber}&pageSize=${pageSize}`);
  }

  getById(id: string) {
    return this.httpClient.get<ImportRun>(this.apiUrl + `/${id}`);
  }

  getErrorsPaged(id: string, pageNumber: number, pageSize: number) {
      return this.httpClient.get<PagedList<ImportRunError>>(this.apiUrl + `/${id}/errors?pageNumber=${pageNumber}&pageSize=${pageSize}`);
  }

  getResultsPaged(id: string, pageNumber: number, pageSize: number, status?: ImportCandidateStatus, search?: string, matchConfidence?: ImportMatchConfidence) {
    let params = new HttpParams().set('pageNumber', pageNumber).set('pageSize', pageSize);
    if (status !== undefined) {
      params = params.set('status', status);
    }
    if (matchConfidence !== undefined) {
      params = params.set('matchConfidence', matchConfidence);
    }
    if (search) {
      params = params.set('search', search);
    }

    return this.httpClient.get<PagedList<ImportCandidate>>(this.apiUrl + `/${id}/results`, {params});
  }

  delete(id: string) {
    return this.httpClient.delete(this.apiUrl + `/${id}`);
  }

  rejectImportCandidate(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/reject`, {});
  }

  restoreImportCandidate(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/restore`, {});
  }

  autoAcceptImportCandidate(id: string) {
    return this.httpClient.post<ImportOutcome>(this.apiUrl + `/${id}/auto-accept`, {});
  }

  acceptImportCandidate(id: string, req: MonitoredSeries) {
    return this.httpClient.post<ImportOutcome>(this.apiUrl + `/${id}/accept`, req);
  }

  updateImportCandidate(id: string, req: UpdateImportCandidate) {
    return this.httpClient.post(this.apiUrl + `/${id}/update`, req);
  }

  dismissImportRunError(id: string) {
    return this.httpClient.delete(this.apiUrl + `/error/${id}/dismiss`);
  }

  retryImportRunError(id: string) {
    return this.httpClient.post(this.apiUrl + `/error/${id}/retry`, {});
  }

}
