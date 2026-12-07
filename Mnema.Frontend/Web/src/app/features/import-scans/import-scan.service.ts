import {inject, Service} from '@angular/core';
import {environment} from "@env/environment";
import {HttpClient, HttpParams} from "@angular/common/http";
import {
  DirectoryImportResult,
  DirectoryImportStatus,
  ImportError,
  ImportScan,
  StartScanRequest,
  UpdateDirectoryImportResult
} from "@mnema/features/import-scans/models";
import {PagedList} from "@mnema/_models/paged-list";
import {MonitoredSeries} from "@mnema/features/monitored-series/monitored-series.service";

@Service()
export class ImportScanService {

  apiUrl = environment.apiUrl + 'ImportScan';
  private readonly httpClient = inject(HttpClient);

  startScan(req: StartScanRequest) {
    return this.httpClient.post(this.apiUrl + '/start-import-scan', req);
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

  getDirectoriesPaged(id: string, pageNumber: number, pageSize: number, status?: DirectoryImportStatus, search?: string) {
    let params = new HttpParams().set('pageNumber', pageNumber).set('pageSize', pageSize);
    if (status !== undefined) {
      params = params.set('status', status);
    }
    if (search) {
      params = params.set('search', search);
    }

    return this.httpClient.get<PagedList<DirectoryImportResult>>(this.apiUrl + `/${id}/directories`, {params});
  }

  delete(id: string) {
    return this.httpClient.delete(this.apiUrl + `/${id}`);
  }

  rejectDirectoryImportResult(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/reject`, {});
  }

  skipDirectoryImportResult(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/skip`, {});
  }

  restoreDirectoryImportResult(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/restore`, {});
  }

  autoAcceptDirectoryImportResult(id: string) {
    return this.httpClient.post(this.apiUrl + `/${id}/auto-accept`, {});
  }

  acceptDirectoryImportResult(id: string, req: MonitoredSeries) {
    return this.httpClient.post(this.apiUrl + `/${id}/accept`, req);
  }

  updateDirectoryImportResult(id: string, req: UpdateDirectoryImportResult) {
    return this.httpClient.post(this.apiUrl + `/${id}/update`, req);
  }

  dismissImportError(id: string) {
    return this.httpClient.delete(this.apiUrl + `/error/${id}/dismiss`);
  }

  retryImportError(id: string) {
    return this.httpClient.post(this.apiUrl + `/error/${id}/retry`, {});
  }

}
