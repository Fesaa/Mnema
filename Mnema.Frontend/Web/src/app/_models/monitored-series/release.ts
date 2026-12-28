import {Provider} from "@mnema/_models/downloads/page";

export type FeedRelease = {
  provider: Provider;
  releaseId: string;
  releaseName: string;
  releaseDate: string;
  contentId?: string | null;
  contentName: string;
  downloadUrl: string;
  isGroupedRelease: boolean;
  seeders: number;
  size?: string | null;
  url?: string | null;
}

export type ReleaseFile = {
  path: string;
  fileName: string;
  size: number;
  volume: string;
  chapter: string;
  score: number;
  isUpgrade: boolean;
  claim: string;
}

export type OpenedReleases = {
  releases: {release: FeedRelease, files: ReleaseFile[]}[];
  failed: number;
  hasMore: boolean;
}

export type DownloadRelease = {
  release: FeedRelease;
  paths: string[];
}

export type DownloadReleasesResult = {
  started: number;
  failed: number;
}
