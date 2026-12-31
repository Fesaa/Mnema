import {isTorrentProvider, Provider} from "@mnema/_models/downloads/page";
import {ComicInfoAgeRating} from "@mnema/_models/settings/preferences";
import {MetadataBag} from "@mnema/_models/downloads/search";
import {PublicationStatus} from "@mnema/_models/monitored-series/series";

export type MonitoredSeries = {
  id: string;
  title: string;
  summary: string;
  coverUrl?: string;
  backgroundUrl?: string;
  backgroundOverlayUrl?: string;
  refUrl?: string;
  provider: Provider;
  baseDir: string;
  format: Format;
  contentFormat: ContentFormat;
  releaseProfileId?: string | null;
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

export function canSearchForMissing(series: Pick<MonitoredSeries, 'provider' | 'externalId'>) {
  return isTorrentProvider(series.provider) && !series.externalId;
}

export type MonitoredSeriesListItem = {
  id: string;
  title: string;
  coverUrl?: string;
  provider: Provider;
  publicationStatus: PublicationStatus;
  ownedChapters: number;
  totalChapters: number;
  nextReleaseDate?: string;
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
  releaseTitle?: string;
  releaseDate?: string;
  price?: number;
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
  Available = 4,
  Locked = 5,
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
