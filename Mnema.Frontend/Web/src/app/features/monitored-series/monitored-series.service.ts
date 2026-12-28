import {inject, Injectable} from '@angular/core';
import {HttpClient, HttpParams} from "@angular/common/http";
import {Observable} from "rxjs";
import {environment} from "@env/environment";
import {GenericBag} from "@mnema/_models/generic-form/form";
import {Provider} from "@mnema/_models/downloads/page";
import {PagedList} from "@mnema/_models/common/paged-list";
import {Series} from "@mnema/_models/monitored-series/series";
import {SearchInfo} from "@mnema/_models/downloads/Info";
import {DownloadRelease, DownloadReleasesResult, OpenedReleases} from "@mnema/_models/monitored-series/release";
import {NgxFileDropEntry} from "ngx-file-drop";
import {StagedUpload} from "@mnema/_models/monitored-series/staged-upload";
import {UpdateDownloadFileMarkers} from "@mnema/_models/downloads/update-download-file-markers";
import {MetadataKind, MetadataProvider} from "@mnema/_models/monitored-series/metadata";
import {MonitoredSeries, MonitoredSeriesListItem, MonitoredSeriesLookup, MonitoredChapter, Cover, MonitoredChapterStatus, FileInfoDto, FileMetadata, RenameFile, RenameFilesResult, UpdateFilesMetadataResult, MonitoredSeriesSearchQuery} from "@mnema/_models/monitored-series/monitored-series";

export const SEARCH_TITLES_KEY = 'search_titles';

@Injectable({
  providedIn: 'root'
})
export class MonitoredSeriesService {

  private readonly httpClient = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl + "MonitoredSeries";

  delete(id: string) {
    return this.httpClient.delete(`${this.baseUrl}/${id}`, {responseType: 'text'});
  }

  all(searchQuery: MonitoredSeriesSearchQuery, pageNumber: number, pageSize: number) {
    let params = new HttpParams()
      .set('pageNumber', pageNumber)
      .set('pageSize', pageSize);

    return this.httpClient.post<PagedList<MonitoredSeriesListItem>>(`${this.baseUrl}/all`, searchQuery, { params });
  }

  lookup(query: string, limit: number = 5) {
    const params = new HttpParams()
      .set('query', query)
      .set('limit', limit);

    return this.httpClient.get<MonitoredSeriesLookup[]>(`${this.baseUrl}/lookup`, { params });
  }

  anyWithoutExternalId() {
    return this.httpClient.get<boolean>(`${this.baseUrl}/any-without-external-id`);
  }

  any() {
    return this.httpClient.get<boolean>(`${this.baseUrl}/any`);
  }

  getInUseProviders() {
    return this.httpClient.get<Provider[]>(`${this.baseUrl}/providers`);
  }

  new(s: MonitoredSeries): Observable<string> {
    return this.httpClient.post<string>(`${this.baseUrl}/new`, s);
  }

  update(s: MonitoredSeries) {
    return this.httpClient.post<string>(`${this.baseUrl}/update`, s);
  }

  get(id: string) {
    return this.httpClient.get<MonitoredSeries>(`${this.baseUrl}/${id}`);
  }

  resolvedSeries(id: string) {
    return this.httpClient.get<Series>(`${this.baseUrl}/${id}/resolved-series`);
  }

  search(id: string) {
    return this.httpClient.get<PagedList<SearchInfo>>(this.baseUrl + `/${id}/search?pageSize=20&pageNumber=0`);
  }

  download(id: string, si: SearchInfo) {
    return this.httpClient.post(`${this.baseUrl}/${id}/download`, si);
  }

  downloadExternalId(id: string) {
    return this.httpClient.post(`${this.baseUrl}/${id}/download-external-id`, {});
  }

  refreshMetadata(id: string) {
    return this.httpClient.post(`${this.baseUrl}/${id}/refresh-metadata`, {});
  }

  autoSearch(id: string, metadata: GenericBag = {}) {
    return this.httpClient.post(`${this.baseUrl}/${id}/auto-search`, metadata);
  }

  searchReleases(id: string, titles: string[] = [], page: number = 1) {
    const metadata: GenericBag = titles.length > 0 ? {[SEARCH_TITLES_KEY]: titles} : {};

    return this.httpClient.post<OpenedReleases>(`${this.baseUrl}/${id}/releases/search`, metadata, {params: {page}});
  }

  downloadReleases(id: string, downloads: DownloadRelease[]) {
    return this.httpClient.post<DownloadReleasesResult>(`${this.baseUrl}/${id}/releases/download`, downloads);
  }

  setChapterStatus(id: string, chapterId: string, status: MonitoredChapterStatus) {
    return this.httpClient.post(`${this.baseUrl}/${id}/${chapterId}/set-status?status=${status}`, {});
  }

  buyChapter(id: string, chapterId: string, price: number) {
    return this.httpClient.post(`${this.baseUrl}/${id}/${chapterId}/buy?price=${price}`, {});
  }

  setReleaseProfile(id: string, profileId: string | null) {
    return this.httpClient.post(`${this.baseUrl}/${id}/release-profile`, {}, {
      params: profileId ? {profileId} : {},
    });
  }

  setOrigin(id: string, chapterIds: string[], releaseName: string) {
    return this.httpClient.post(`${this.baseUrl}/${id}/origin`, {chapterIds, releaseName});
  }

  covers(id: string) {
    return this.httpClient.get<Cover[]>(`${this.baseUrl}/${id}/covers`);
  }

  updateCovers(id: string, chapterIds: string[], coverUrl: string) {
    return this.httpClient.post(`${this.baseUrl}/${id}/covers`, {chapterIds, coverUrl});
  }

  combine(id: string, chapterIds: string[]) {
    return this.httpClient.post(`${this.baseUrl}/${id}/combine`, {chapterIds});
  }

  renamePreview(id: string) {
    return this.httpClient.get<RenameFile[]>(`${this.baseUrl}/${id}/rename`);
  }

  updateAllFileMetadata(id: string) {
    return this.httpClient.post<UpdateFilesMetadataResult>(`${this.baseUrl}/${id}/file-metadata/update-all`, {});
  }

  rename(id: string, paths: string[]) {
    return this.httpClient.post<RenameFilesResult>(`${this.baseUrl}/${id}/rename`, {paths});
  }

  coverUrl(id: string, chapterId: string, version?: string) {
    let url = `${this.baseUrl}/${id}/${chapterId}/cover`;

    if (version) {
      url += `?v=${encodeURIComponent(version)}`;
    }

    return url;
  }

  missingChapters(pageNumber: number, pageSize: number) {
    return this.httpClient.get<PagedList<MonitoredChapter>>(`${this.baseUrl}/missing-chapters?pageNumber=${pageNumber}&pageSize=${pageSize}`);
  }

  getFileInfo(id: string, path: string) {
    const filePath = encodeURIComponent(path);
    return this.httpClient.get<FileInfoDto>(`${this.baseUrl}/${id}/file-info?filePath=${filePath}`);
  }

  getChapterMetadata(id: string, chapterId?: string) {
    if (!chapterId) {
      chapterId = '00000000-0000-0000-0000-000000000000'
    }

    return this.httpClient.get<FileMetadata>(`${this.baseUrl}/${id}/${chapterId}/metadata`);
  }

  writeFileMetadata(id: string, path: string, metadata: FileMetadata) {
    const filePath = encodeURIComponent(path);
    return this.httpClient.post(`${this.baseUrl}/${id}/file-metadata?filePath=${filePath}`, metadata);
  }

  /**
   * @param start import right away, otherwise the files are staged and returned to be reviewed. Use
   * {@link startUpload} or {@link cancelUpload} afterwards
   */
  async upload(id: string, files: NgxFileDropEntry[], start = true) {
    const formData = await this.toFormData(files);
    formData.append('start', String(start));

    return this.httpClient.post<StagedUpload | null>(`${this.baseUrl}/${id}/upload`, formData, {
      reportUploadProgress: true,
      observe: 'events'
    });
  }

  /**
   * Upload files for a series known only by its metadata provider id, without a monitored series
   */
  async uploadForExternalId(provider: MetadataProvider, externalId: string, baseDir: string, files: NgxFileDropEntry[], start = true,
                            kind = MetadataKind.Series) {
    const formData = await this.toFormData(files);
    formData.append('provider', provider.toString());
    formData.append('externalId', externalId);
    formData.append('kind', kind.toString());
    formData.append('start', String(start));
    if (baseDir) formData.append('baseDir', baseDir);

    return this.httpClient.post<StagedUpload | null>(`${this.baseUrl}/upload`, formData, {
      reportUploadProgress: true,
      observe: 'events'
    });
  }

  /**
   * Import a staged upload with the given markers
   */
  startUpload(id: string, files: UpdateDownloadFileMarkers[]) {
    return this.httpClient.post(`${this.baseUrl}/upload/${id}/start`, files);
  }

  /**
   * Remove a staged upload and its files
   */
  cancelUpload(id: string) {
    return this.httpClient.delete(`${this.baseUrl}/upload/${id}`);
  }

  private async toFormData(files: NgxFileDropEntry[]) {
    const formData = new FormData();
    const filePromises: Promise<void>[] = [];

    for (const file of files) {
      if (file.fileEntry.isFile) {
        const fileEntry = file.fileEntry as FileSystemFileEntry;

        filePromises.push(new Promise<void>((resolve) => {
          fileEntry.file((file: File) => {
            formData.append('files', file, file.name);
            resolve();
          });
        }));
      }
    }

    await Promise.all(filePromises);
    return formData;
  }

}
