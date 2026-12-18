import {MetadataKind, MetadataProvider} from "@mnema/features/monitored-series/metadata.service";
import {PublicationStatus} from "@mnema/page/_components/series-info/_types";
import {inject, Injectable} from '@angular/core';
import {HttpClient, HttpParams} from "@angular/common/http";
import {Observable, of, tap} from "rxjs";
import {environment} from "@env/environment";
import {FormDefinition} from "@mnema/generic-form/form";
import {Provider} from "@mnema/_models/page";
import {PagedList} from "@mnema/_models/paged-list";
import {Series} from "@mnema/page/_components/series-info/_types";
import {SearchInfo} from "@mnema/_models/Info";
import {MetadataBag} from "@mnema/_models/search";
import {ComicInfoAgeRating} from "@mnema/_models/preferences";
import {NgxFileDropEntry} from "ngx-file-drop";
import {StagedUpload} from "@mnema/_models/staged-upload";
import {UpdateDownloadFileMarkers} from "@mnema/_models/update-download-file-markers";

export type MonitoredSeries = {
  id: string;
  title: string;
  summary: string;
  coverUrl?: string;
  refUrl?: string;
  provider: Provider;
  baseDir: string;
  format: Format;
  contentFormat: ContentFormat;
  hardcoverId: string,
  mangaBakaId: string;
  mangaBakaCollectionId?: string;
  externalId: string;
  titleOverride: string;
  validTitles: string[];
  publicationStatus?: PublicationStatus;
  lastDataRefreshUtc: string;
  chapters: MonitoredChapter[];
  unMatchedChapters: RawFile[];
  metadata: MetadataBag;
}

export type MonitoredSeriesLookup = {
  id: string;
  title: string;
  coverUrl?: string;
  provider: Provider;
}

export type RawFile = {
  path: string;
  chapter: string;
  volume: string;
}

export enum Format {
  Archive = 0,
  Epub = 1,
}

export const Formats = [Format.Archive, Format.Epub];

export enum ContentFormat {
  Manga = 0,
  LightNovel = 1,
  Book = 2,
  Comic = 3,
}

export type MonitoredChapter = {
  id: string;
  externalId: string;
  seriesId: string;
  seriesTitle: string;
  status: MonitoredChapterStatus;
  title: string;
  summary: string;
  volume: string;
  chapter: string;
  coverUrl?: string;
  refUrl?: string;
  filePath?: string;
  releaseDate?: string;
  lastModifiedUtc: string;
}

export type Cover = {
  url: string;
  extension: string;
  volume: string;
  chapter: string;
}

export enum MonitoredChapterStatus {
  NotMonitored = 0,
  Missing = 1,
  Upcoming = 2,
  Importing = 3,
  Available = 4
}

export const MonitoredChapterStatuses = [
  MonitoredChapterStatus.NotMonitored,
  MonitoredChapterStatus.Missing,
  MonitoredChapterStatus.Upcoming,
  MonitoredChapterStatus.Importing,
  MonitoredChapterStatus.Available,
]

export interface FileInfoDto {
  path: string;
  volume: string;
  chapter: string;
  metadata: FileMetadata | null;
}

export interface FileMetadata {
  title: string;
  summary: string;
  volume: string;
  chapter: string;
  ageRating: ComicInfoAgeRating;

  genres: string[];
  tags: string[];
  webLinks: { url: string }[];

  writers: string[];
  colorists: string[];
  letterers: string[];
  translators: string[];
  publishers: string[];

  isbn: string;
  count: number;
}

export interface RenameFile {
  currentPath: string;
  newPath: string;
  chapterIds: string[];
}

export interface RenameFilesResult {
  renamed: number;
  errors: string[];
}

export interface UpdateFilesMetadataResult {
  updated: number;
  skipped: number;
  errors: string[];
}

export interface MonitoredSeriesSearchQuery {
  query: string;
  provider: Provider | null;
  format: Format | null;
  publicationStatus: PublicationStatus | null;
}

@Injectable({
  providedIn: 'root'
})
export class MonitoredSeriesService {

  private readonly httpClient = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl + "MonitoredSeries";

  private _cachedForm?: FormDefinition;

  delete(id: string) {
    return this.httpClient.delete(`${this.baseUrl}/${id}`, {responseType: 'text'});
  }

  all(searchQuery: MonitoredSeriesSearchQuery, pageNumber: number, pageSize: number) {
    let params = new HttpParams()
      .set('pageNumber', pageNumber)
      .set('pageSize', pageSize);

    return this.httpClient.post<PagedList<MonitoredSeries>>(`${this.baseUrl}/all`, searchQuery, { params });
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

  setChapterStatus(id: string, chapterId: string, status: MonitoredChapterStatus) {
    return this.httpClient.post(`${this.baseUrl}/${id}/${chapterId}/set-status?status=${status}`, {});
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

  getMetadataForm(provider: Provider) {
    return this.httpClient.get<FormDefinition>(`${this.baseUrl}/metadata-form?provider=${provider}`);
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

  getForm() {
    if (this._cachedForm) {
      return of(this._cachedForm);
    }

    return this.httpClient.get<FormDefinition>(`${this.baseUrl}/form`).pipe(
      tap(form => {
        if (environment.production) {
          this._cachedForm = form;
        }
      }),
    );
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
