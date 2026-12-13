import {IntegrationType} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/integration.service";

export enum ImportSource {
  Directory = 0,
  Integration = 1,
}

export interface ImportRun {
  id: string;
  source: ImportSource;
  rootDir?: string;
  integrationId?: string;
  integrationType?: IntegrationType;
  resultCount: number;
  queuedCount: number;
  importedCount: number;
  rejectedCount: number;
  skippedCount: number;
  importRunErrorCount: number;
  metadata?: Record<string, string[]>;
  status: ImportRunStatus;
  startedUtc: string;
  finishedUtc?: string;
  createdUtc: string;
  lastModifiedUtc: string;
}

export enum ImportRunStatus {
  Queued = 0,
  Started = 1,
  Finished = 2,
  Failed = 3,
}

export interface ImportCandidate {
  id: string;
  externalId: string;
  status: ImportCandidateStatus;
  matchConfidence: ImportMatchConfidence;
  failureReason?: ImportFailureReason | null;
  importRunId: string;
  monitoredSeriesId: string;
  baseDir: string;
  directoryName: string;
  parsedSeriesName: string;
  parsedHardcoverId: number;
  parsedMangaBakaId: number;
  files: string[];
  metadata: Record<string, string[]>;
  createdUtc: string;
  lastModifiedUtc: string;
}

export interface UpdateImportCandidate {
  parsedSeriesName: string;
  parsedHardcoverId: number;
  parsedMangaBakaId: number;
}

export enum ImportCandidateStatus {
  Queued = 0,
  Rejected = 1,
  Imported = 2,
  Skipped = 3,
}

export enum ImportMatchConfidence {
  None = 0,
  Guessed = 1,
  Exact = 2,
}

export interface ImportRunError {
  id: string;
  type: ImportRunErrorType;
  reference: string;
  message: string;
  stackTrace?: string;
  createdUtc: string;
  lastModifiedUtc: string;
}

export enum ImportRunErrorType {
  UnknownDirectory = 0,
  GenericException = 1,
  MixedContentFormats = 2,
  FailedToParseContentFormat = 3,
  FailedToParseSeries = 4,
  IntegrationFailure = 5,
}

export enum ImportFailureReason {
  Unexpected = 0,
  NotFound = 1,
  AlreadyHandled = 2,
  AlreadyMonitored = 3,
  UnknownDirectory = 4,
  MissingSeriesName = 5,
  MissingProviderId = 6,
  InvalidMetadata = 7,
}

export interface ImportOutcome {
  id: string;
  monitoredSeriesId?: string | null;
  failureReason?: ImportFailureReason | null;
  succeeded: boolean;
}

export interface BulkImportOutcome {
  succeeded: number;
  failed: number;
  failures: ImportOutcome[];
}

export interface StartScanRequest {
  rootDir: string;
}
