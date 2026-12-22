export const EmptyGuid = '00000000-0000-0000-0000-000000000000';

export enum RuleAction {
  Score = 0,
  Reject = 1,
}

export enum RuleField {
  Name = 0,
  FileName = 1,
  ReleaseTitle = 2,
  Group = 3,
  Source = 4,
  FileSize = 5,
}

export enum RuleOperator {
  Contains = 0,
  Regex = 1,
  AnyOf = 2,
  Between = 3,
}

export enum ReleaseSource {
  Unknown = 0,
  Digital = 1,
  DigitalCompilation = 2,
}

export enum ReleaseVerdict {
  Accepted = 0,
  Rejected = 1,
  BelowMinimum = 2,
}

export interface RuleCondition {
  field: RuleField;
  operator: RuleOperator;
  values: string[];
  negate: boolean;
}

export interface ReleaseRule {
  name: string;
  enabled: boolean;
  conditions: RuleCondition[];
  action: RuleAction;
  score: number;
}

export interface ReleaseProfile {
  id: string;
  name: string;
  isDefault: boolean;
  minimumScore: number;
  upgradesEnabled: boolean;
  upgradeUntilScore: number;
  rules: ReleaseRule[];
}

export interface TestReleaseProfile {
  profile: ReleaseProfile;
  fileName: string;
  releaseTitle: string;
  /** In bytes */
  fileSize: number;
}

export interface ReleaseProfileTestResult {
  groups: string[];
  source: ReleaseSource;
  matchedRules: ReleaseRule[];
  score: number;
  verdict: ReleaseVerdict;
}
