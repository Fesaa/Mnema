import {IntegrationType} from "@mnema/settings/settings/_components/integrations-settings/_components/integration/integration.service";

export enum ImportScanSource {
  Directory = 0,
  Integration = 1,
}

export interface ImportScan {
  id: string;
  source: ImportScanSource;
  rootDir?: string;
  integrationId?: string;
  integrationType?: IntegrationType;
  resultCount: number;
  queuedCount: number;
  importedCount: number;
  rejectedCount: number;
  skippedCount: number;
  importErrorCount: number;
  metadata?: Record<string, string[]>;
  status: ImportScanStatus;
  startedUtc: string;
  finishedUtc?: string;
  createdUtc: string;
  lastModifiedUtc: string;
}

export enum ImportScanStatus {
  Queued = 0,
  Started = 1,
  Finished = 2,
  Failed = 3,
}

export interface ImportScanResult {
  id: string;
  externalId: string;
  status: ImportResultStatus;
  matchConfidence: ImportMatchConfidence;
  importScanId: string;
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

export interface UpdateImportScanResult {
  parsedSeriesName: string;
  parsedHardcoverId: number;
  parsedMangaBakaId: number;
}

export enum ImportResultStatus {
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

export interface ImportError {
  id: string;
  type: ImportErrorType;
  reference: string;
  message: string;
  stackTrace?: string;
  createdUtc: string;
  lastModifiedUtc: string;
}

export enum ImportErrorType {
  UnknownDirectory = 0,
  GenericException = 1,
  MixedContentFormats = 2,
  FailedToParseContentFormat = 3,
  FailedToParseSeries = 4,
  IntegrationFailure = 5,
}

export interface ImportAllResult {
  imported: number;
  failed: number;
}

export interface BulkImportResult {
  succeeded: number;
  failed: number;
}

export interface StartScanRequest {
  rootDir: string;
}
