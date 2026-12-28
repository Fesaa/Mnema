
export interface ReleaseInfo {
  title: string;
  description: string;
  url: string;
  version: string;
  isInstalled: boolean;
  isPrerelease: boolean;
  releaseDate: string;
  added: string[];
  removed: string[];
  changed: string[];
  fixed: string[];
}
