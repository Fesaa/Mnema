import {Provider} from "@mnema/_models/downloads/page";
import {ContentAction} from "@mnema/_models/downloads/content-action";

export type InfoStat = {
  provider: Provider;
  id: string;
  contentState: ContentState;
  name: string;
  refUrl: string;
  size: string;
  downloading: boolean;
  progress: number;
  estimated?: number;
  speedType: SpeedType;
  speed: number;
  downloadDir: string;
  allowedActions: ContentAction[];
}

export enum ContentState {
  Queued = 0,
  Loading = 1,
  Waiting = 2,
  Ready = 3,
  Downloading = 4,
  Cleanup = 5,
}

export enum SpeedType {
  BYTES,
  VOLUMES,
  IMAGES,
}

export type StatsResponse = {
  running: InfoStat[];
}
