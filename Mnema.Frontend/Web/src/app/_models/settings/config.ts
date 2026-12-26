
export type AutoSearchPreset = {
  name: string;
  titles: string[];
}

export type Config = {
  maxConcurrentImages: number;
  subscriptionRefreshHour: number;
  version: string;
  firstInstalledVersion: string;
  installDate: Date;
  lastUpdateDate: Date;
  autoDisableProviderAfter: number;
  imageConversionLossless: boolean;
  imageConversionQuality: number;
  searchPresets: AutoSearchPreset[];
}

export type UpdateServerSettings = {
  maxConcurrentImages: number;
  autoDisableProviderAfter: number;
  imageConversionLossless: boolean;
  imageConversionQuality: number;
  searchPresets: AutoSearchPreset[];
}
