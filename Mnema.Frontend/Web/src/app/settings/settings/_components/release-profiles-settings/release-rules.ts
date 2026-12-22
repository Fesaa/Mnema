import {translate} from "@jsverse/transloco";
import {ReleaseRule, RuleAction, RuleCondition, RuleField, RuleOperator} from "@mnema/_models/settings/release-profile";

export type RuleDraft = ReleaseRule & { key: number };
export type RuleProblem = 'name' | 'value' | 'size' | 'score';

const TextOperators = [RuleOperator.Contains, RuleOperator.Regex];

export const FieldOperators: Record<RuleField, RuleOperator[]> = {
  [RuleField.Name]: TextOperators,
  [RuleField.FileName]: TextOperators,
  [RuleField.ReleaseTitle]: TextOperators,
  [RuleField.Group]: [RuleOperator.AnyOf, RuleOperator.Regex],
  [RuleField.Source]: [RuleOperator.AnyOf],
  [RuleField.FileSize]: [RuleOperator.Between],
};

let nextKey = 0;

export function toDraft(rule: ReleaseRule): RuleDraft {
  return {...rule, conditions: rule.conditions.map(mergeRegexes), key: nextKey++};
}

export function fromDraft({key, ...rule}: RuleDraft): ReleaseRule {
  return {...rule, name: rule.name.trim()};
}

export function newRule(): RuleDraft {
  return toDraft({name: '', enabled: true, conditions: [newCondition()], action: RuleAction.Score, score: 10});
}

export function newCondition(field = RuleField.Name): RuleCondition {
  const operator = FieldOperators[field][0];
  return {field, operator, values: emptyValues(operator), negate: false};
}

export function withField(condition: RuleCondition, field: RuleField): RuleCondition {
  const keep = field !== RuleField.Source && condition.field !== RuleField.Source
    && FieldOperators[field].includes(condition.operator);

  return keep ? {...condition, field} : newCondition(field);
}

export function withOperator(condition: RuleCondition, operator: RuleOperator, negate: boolean): RuleCondition {
  const keep = operator === condition.operator || condition.values.length === 1;
  return {...condition, operator, negate, values: keep ? condition.values : emptyValues(operator)};
}

export function ruleProblem(rule: ReleaseRule): RuleProblem | null {
  if (!rule.name.trim()) return 'name';

  for (const {operator, values} of rule.conditions) {
    if (operator === RuleOperator.Between) {
      const [minimum, maximum] = values;
      if (!minimum && !maximum) return 'value';
      if (minimum && maximum && Number(minimum) > Number(maximum)) return 'size';
    } else if (values.length === 0 || values.some(v => !v.trim())) {
      return 'value';
    }
  }

  return rule.action === RuleAction.Score && !Number.isInteger(rule.score) ? 'score' : null;
}

/** The score of a file that matches every rule in its favour */
export function highestScore(rules: ReleaseRule[]) {
  return rules
    .filter(r => r.enabled && r.action === RuleAction.Score && r.score > 0)
    .reduce((total, r) => total + r.score, 0);
}

export function effectLabel(rule: ReleaseRule) {
  return rule.action === RuleAction.Reject ? translate('settings.release-rule.never') : scoreLabel(rule.score);
}

export function effectPill(rule: ReleaseRule) {
  return rule.action === RuleAction.Reject ? 'danger' : scorePill(rule.score);
}

export function scoreLabel(score: number) {
  if (!Number.isFinite(score)) return '–';
  return score > 0 ? `+${score}` : `${score}`.replace('-', '−');
}

export function scorePill(score: number) {
  if (score > 0) return 'success';
  return score < 0 ? 'warning' : 'muted';
}

export function comparisonKey(operator: RuleOperator, negate: boolean) {
  return `comparison.${negate ? 'not-' : ''}${RuleOperator[operator]}`;
}

function emptyValues(operator: RuleOperator) {
  return operator === RuleOperator.Between ? ['', ''] : [];
}

// The editor has one input for a regex
function mergeRegexes(condition: RuleCondition): RuleCondition {
  if (condition.operator !== RuleOperator.Regex || condition.values.length < 2) return condition;

  return {...condition, values: [condition.values.map(v => `(?:${v})`).join('|')]};
}
