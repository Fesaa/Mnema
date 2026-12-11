import {inject, Service} from '@angular/core';
import {environment} from "@env/environment";
import {HttpClient, HttpParams} from "@angular/common/http";
import {
  ImportScanResult,
  ImportResultStatus,
  ImportError,
  ImportScan,
  ImportMatchConfidence,
  ImportAllResult,
  BulkImportResult,
  StartScanRequest,
  UpdateImportScanResult
} from "@mnema/features/import-scans/models";
import {FormDefinition} from "@mnema/generic-form/form";
import {IntegrationType} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/integration.service";
import {PagedList} from "@mnema/_models/paged-list";
import {MonitoredSeries} from "@mnema/features/monitored-series/monitored-series.service";

@Service()
export class ImportScanService {

  apiUrl = environment.apiUrl + 'ImportScan';
  private readonly httpClient = inject(HttpClient);

  startScan(req: StartScanRequest) {
    return this.httpClient.post(this.apiUrl + '/start-import-scan', req);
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
    return this.httpClient.post<ImportAllResult>(this.apiUrl + `/${id}/auto-accept-exact`, {});
  }

  rejectMany(ids: string[]) {
    return this.httpClient.post<BulkImportResult>(this.apiUrl + '/reject-many', {ids});
  }

  skipMany(ids: string[]) {
    return this.httpClient.post<BulkImportResult>(this.apiUrl + '/skip-many', {ids});
  }

  autoAcceptMany(ids: string[]) {
    return this.httpClient.post<BulkImportResult>(this.apiUrl + '/auto-accept-many', {ids});
  }

  getPagedScans(pageNumber: number, pageSize: number) {
    return this.httpClient.get<PagedList<ImportScan>>(this.apiUrl + `/paged?pageNumber=${pageNumber}&pageSize=${pageSize}`);
  }

  getById(id: string) {
    return this.httpClient.get<ImportScan>(this.apiUrl + `/${id}`);
  }

  getErrorsPaged(id: string, pageNumber: number, pageSize: number) {
      return this.httpClient.get<PagedList<ImportError>>(this.apiUrl + `/${id}/errors?pageNumber=${pageNumber}&pageSize=${pageSize}`);
  }

  getResultsPaged(id: string, pageNumber: number, pageSize: number, status?: ImportResultStatus, search?: string, matchConfidence?: ImportMatchConfidence) {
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

    return this.httpClient.get<PagedList<ImportScanResult>>(this.apiUrl + `/${id}/results`, {params});
  }

  delete(id: string) {
    return this.httpClient.delete(this.apiUrl + `/${id}`);
  }

  rejectImportScanResult(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/reject`, {});
  }

  skipImportScanResult(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/skip`, {});
  }

  restoreImportScanResult(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/restore`, {});
  }

  autoAcceptImportScanResult(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/auto-accept`, {});
  }

  acceptImportScanResult(id: string, req: MonitoredSeries) {
    return this.httpClient.post(this.apiUrl + `/${id}/accept`, req);
  }

  updateImportScanResult(id: string, req: UpdateImportScanResult) {
    return this.httpClient.post(this.apiUrl + `/${id}/update`, req);
  }

  dismissImportError(id: string) {
    return this.httpClient.delete(this.apiUrl + `/error/${id}/dismiss`);
  }

  retryImportError(id: string) {
    return this.httpClient.post(this.apiUrl + `/error/${id}/retry`, {});
  }

}
