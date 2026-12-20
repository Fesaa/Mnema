import {Series} from "@mnema/_models/monitored-series/series";
import {ContentFormat} from "@mnema/_models/monitored-series/monitored-series";

export enum MetadataProvider {
  Hardcover = 0,
  Mangabaka = 1,
  Upstream = 3,
}

export enum MetadataKind {
  Series = 0,
  Book = 1,
}

export interface SeriesReference {
  id: string;
  title: string;
  position?: number | null;
}

export const MetadataProviders = [MetadataProvider.Hardcover, MetadataProvider.Mangabaka, MetadataProvider.Upstream];

export interface MetadataSearchResult extends Series {
  monitoredSeriesId: string[];
  contentFormat?: ContentFormat | null;
  knownVolumes?: number | null;
  knownChapters?: number | null;
  kind?: MetadataKind;
  partOfSeries?: SeriesReference | null;
}

export interface MangabakaCollection {
  id: string;
  seriesId: number;
  title?: string;
  type?: string;
  medium?: string;
  countMain: number;
  countExtra: number;
  countOther: number;
  languageIso?: string;
  publisherName?: string;
}

export interface MetadataStatus {
  mangabakaReady: boolean;
  hardcoverConfigured: boolean;
}
