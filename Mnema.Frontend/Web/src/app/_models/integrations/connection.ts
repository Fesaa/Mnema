export interface Connection {
  id: string;
  name: string;
  type: ConnectionType;
  followedEvents: ConnectionEvent[];
  metadata: { [key: string]: string[] };
}

export enum ConnectionType {
  Discord = 0,
  Kavita = 1,
  Native = 2,
}

export const ConnectionTypes = [ConnectionType.Discord, ConnectionType.Kavita, ConnectionType.Native];

export enum ConnectionEvent {
  DownloadStarted = 0,
  DownloadFinished = 1,
  DownloadFailure = 2,
  SubscriptionExhausted = 3,
  SeriesMonitored = 4,
  SeriesUnmonitored = 5,
  TooManyForAutomatedDownload = 6,
  IntegrationEvents = 7,
  Exception = 8,
  GenericDownloadInfo = 9,
  ProviderSettingEvents= 10,
  ChaptersPurchased = 11,
  ChaptersNotPurchased = 12,
}
