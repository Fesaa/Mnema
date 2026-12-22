import {Provider} from "@mnema/_models/downloads/page";

export enum AcquisitionOrigin {
  Feed = 0,
  Manual = 1,
  Search = 2,
  Assigned = 3,
}

export enum AcquisitionState {
  Pending = 0,
  Imported = 1,
  Failed = 2,
  Cancelled = 3,
}

export enum AcquiredFileState {
  Pending = 0,
  Imported = 1,
  Superseded = 2,
  Skipped = 3,
  Failed = 4,
}

export interface AcquiredRelease {
  id: string;
  provider: Provider;
  releaseId: string;
  title: string;
  monitoredSeriesId: string | null;
  seriesTitle: string | null;
  origin: AcquisitionOrigin;
  state: AcquisitionState;
  failureReason: string | null;
  files: AcquiredFile[];
  createdUtc: string;
}

export interface AcquiredFile {
  id: string;
  fileName: string;
  fileSize: number;
  state: AcquiredFileState;
  importedPath: string | null;
}

export interface AcquisitionStateCount {
  state: AcquisitionState;
  count: number;
}
