import {Provider} from "@mnema/_models/downloads/page";

/** Baseline (0) is only used by the server, and never returned */
export enum ChapterPurchaseState {
  Pending = 1,
  Bought = 2,
  NotBought = 3,
  AlreadyUnlocked = 4,
}

export interface ChapterPurchase {
  id: string;
  /** Null if the series has been deleted */
  monitoredSeriesId: string | null;
  seriesTitle: string;
  provider: Provider;
  externalId: string;
  title: string;
  coverUrl: string | null;
  price: number | null;
  state: ChapterPurchaseState;
  failureReason: string | null;
  createdUtc: string;
}

export interface ChapterPurchaseStateCount {
  state: ChapterPurchaseState;
  count: number;
}
