import {MetadataBag} from "@mnema/_models/downloads/search";

export interface Integration {
  id: string;
  name: string;
  isFailed: boolean;
  failedAt: Date;
  type: IntegrationType,
  metadata: MetadataBag,
}

export enum IntegrationType {
  QBitTorrent = 0,
  Madokami = 1,
  Kavita = 2,
}
