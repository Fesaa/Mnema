import {Provider} from "./page";

export enum ReleaseFilterField {
  Title = 0,
  Description = 1,
  Category = 2,
  SizeBytes = 3,
  Seeders = 4,
  AgeHours = 5,
}

export enum ReleaseFilterFieldType {
  Text = 0,
  Number = 1,
}

export enum ReleaseFilterOperator {
  Contains = 0,
  NotContains = 1,
  Equals = 2,
  NotEquals = 3,
  Regex = 4,
  GreaterThan = 5,
  LessThan = 6,
}

export enum ReleaseFilterAction {
  Reject = 0,
  Score = 1,
}

export enum ReleaseDecisionStatus {
  Rejected = 0,
  Selected = 1,
  Ignored = 2,
}

export interface ReleaseFilterRule {
  id: string;
  name: string;
  field: ReleaseFilterField;
  operator: ReleaseFilterOperator;
  value: string;
  action: ReleaseFilterAction;
  score: number;
  order: number;
  enabled: boolean;
  provider?: Provider | null;
  createdUtc: string;
  lastModifiedUtc: string;
}

export type ReleaseFilterRulePatch = Partial<Omit<ReleaseFilterRule, 'id' | 'createdUtc' | 'lastModifiedUtc'>> & {
  clearProvider?: boolean;
};

export interface ReleaseFilterFieldInfo {
  field: ReleaseFilterField;
  type: ReleaseFilterFieldType;
  operators: ReleaseFilterOperator[];
}

export interface ReleaseDecision {
  id: string;
  provider: Provider;
  releaseId: string;
  status: ReleaseDecisionStatus;
  score: number;
  reason: string;
  ruleId?: string | null;
  createdUtc: string;
}
