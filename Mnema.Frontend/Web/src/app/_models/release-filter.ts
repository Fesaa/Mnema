import {Provider} from "./page";

export enum ReleaseFilterField {
  Title = 0,
  Description = 1,
  Category = 2,
  SizeBytes = 3,
  Seeders = 4,
  AgeHours = 5,
  Trusted = 6,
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
  type: number;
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

const OPERATOR_TEXT: Record<ReleaseFilterOperator, string> = {
  [ReleaseFilterOperator.Contains]: 'contains',
  [ReleaseFilterOperator.NotContains]: 'does not contain',
  [ReleaseFilterOperator.Equals]: 'equals',
  [ReleaseFilterOperator.NotEquals]: 'does not equal',
  [ReleaseFilterOperator.Regex]: 'matches regex',
  [ReleaseFilterOperator.GreaterThan]: '>',
  [ReleaseFilterOperator.LessThan]: '<',
};

export function describeRule(rule: Pick<ReleaseFilterRule, 'field' | 'operator' | 'value' | 'action' | 'score'>): string {
  const action = rule.action === ReleaseFilterAction.Reject ? 'Reject' : 'Score';
  const score = rule.action === ReleaseFilterAction.Score
    ? ` (${rule.score >= 0 ? '+' : ''}${rule.score} pts)`
    : '';
  return `${action} if ${ReleaseFilterField[rule.field]} ${OPERATOR_TEXT[rule.operator]} '${rule.value}'${score}`;
}
