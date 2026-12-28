
export type AutoSearchPreset = {
  name: string;
  titles: string[];
}

export type Config = {
  host: string;
  downloadDir: string;
  language: string;
  maxConcurrentImages: number;
  subscriptionRefreshHour: number;
  installedVersion: string;
  firstInstalledVersion: string;
  installDate: Date;
  lastUpdateDate: Date;
  autoDisableProviderAfter: number;
  imageConversionLossless: boolean;
  imageConversionQuality: number;
  searchPresets: AutoSearchPreset[];
}

export type UpdateServerSettings = {
  host: string;
  downloadDir: string;
  language: string;
  maxConcurrentImages: number;
  autoDisableProviderAfter: number;
  imageConversionLossless: boolean;
  imageConversionQuality: number;
  searchPresets: AutoSearchPreset[];
}
