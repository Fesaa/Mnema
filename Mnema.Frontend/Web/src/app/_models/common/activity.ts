export enum ActivityCategory {
  Metadata = 0,
  Releases = 1,
  Database = 2,
  Search = 3,
}

export enum ActivityStatus {
  Running = 0,
  Succeeded = 1,
  Failed = 2,
}

export interface Activity {
  id: string;
  category: ActivityCategory;
  title: string;
  description: string;
  status: ActivityStatus;
  stageWeights: number[];
  stage: number;
  stageProgress?: number | null;
  startedUtc: string;
  finishedUtc?: string | null;
  revision: number;
}
