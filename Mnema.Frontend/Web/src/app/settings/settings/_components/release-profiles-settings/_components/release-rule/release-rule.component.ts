import {ChangeDetectionStrategy, Component, computed, input, model, output} from '@angular/core';
import {TranslocoDirective} from "@jsverse/transloco";
import {ReleaseSource, RuleAction, RuleCondition, RuleField, RuleOperator} from "@mnema/_models/settings/release-profile";
import {
  comparisonKey,
  effectLabel,
  effectPill,
  FieldOperators,
  newCondition,
  RuleDraft,
  ruleProblem,
  withField,
  withOperator
} from "@mnema/settings/settings/_components/release-profiles-settings/release-rules";
import {PillInputComponent} from "@mnema/shared/form/pill-input/pill-input.component";

@Component({
  selector: 'app-release-rule',
  imports: [
    TranslocoDirective,
    PillInputComponent,
  ],
  templateUrl: './release-rule.component.html',
  styleUrl: './release-rule.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseRuleComponent {

  rule = model.required<RuleDraft>();
  open = input(false);
  knownGroups = input<string[]>([]);

  toggled = output<void>();
  removed = output<void>();

  protected readonly id = computed(() => `rule-${this.rule().key}`);
  protected readonly problem = computed(() => ruleProblem(this.rule()));

  protected readonly RuleAction = RuleAction;
  protected readonly RuleField = RuleField;
  protected readonly RuleOperator = RuleOperator;
  protected readonly effectLabel = effectLabel;
  protected readonly effectPill = effectPill;
  protected readonly comparisonKey = comparisonKey;

  protected readonly fields = [
    RuleField.Name, RuleField.Group, RuleField.Source, RuleField.FileSize, RuleField.FileName, RuleField.ReleaseTitle,
  ];
  protected readonly sources = [ReleaseSource.Digital, ReleaseSource.DigitalCompilation, ReleaseSource.Unknown]
    .map(source => ReleaseSource[source]);

  protected comparisons(field: RuleField) {
    return FieldOperators[field].flatMap(operator => [{operator, negate: false}, {operator, negate: true}]);
  }

  protected patch(changes: Partial<RuleDraft>) {
    this.rule.update(rule => ({...rule, ...changes}));
  }

  protected setField(index: number, field: string) {
    this.updateCondition(index, condition => withField(condition, Number(field)));
  }

  protected setComparison(index: number, option: number) {
    this.updateCondition(index, condition => {
      const {operator, negate} = this.comparisons(condition.field)[option];
      return withOperator(condition, operator, negate);
    });
  }

  protected setValues(index: number, values: string[]) {
    this.updateCondition(index, condition => ({...condition, values}));
  }

  protected toggleSource(index: number, source: string) {
    const values = this.rule().conditions[index].values;
    this.setValues(index, values.includes(source) ? values.filter(v => v !== source) : [...values, source]);
  }

  protected addCondition() {
    this.patch({conditions: [...this.rule().conditions, newCondition()]});
  }

  protected removeCondition(index: number) {
    this.patch({conditions: this.rule().conditions.filter((_, i) => i !== index)});
  }

  private updateCondition(index: number, update: (condition: RuleCondition) => RuleCondition) {
    this.patch({conditions: this.rule().conditions.map((c, i) => i === index ? update(c) : c)});
  }
}
