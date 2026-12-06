import {ChangeDetectionStrategy, Component, computed, input, linkedSignal, output} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {InUseProviders, Provider} from '@mnema/_models/page';
import {
  ReleaseFilterAction,
  ReleaseFilterField,
  ReleaseFilterFieldInfo,
  ReleaseFilterFieldType,
  ReleaseFilterOperator,
  ReleaseFilterRule
} from '@mnema/_models/release-filter';
import {ReleaseFilterFieldPipe} from '@mnema/_pipes/release-filter-field.pipe';
import {ReleaseFilterOperatorPipe} from '@mnema/_pipes/release-filter-operator.pipe';
import {ReleaseFilterActionPipe} from '@mnema/_pipes/release-filter-action.pipe';
import {ProviderNamePipe} from '@mnema/_pipes/provider-name.pipe';

@Component({
  selector: 'app-release-filter-rule-editor',
  imports: [
    TranslocoDirective,
    ReleaseFilterFieldPipe,
    ReleaseFilterOperatorPipe,
    ReleaseFilterActionPipe,
    ProviderNamePipe,
  ],
  templateUrl: './release-filter-rule-editor.component.html',
  styleUrl: './release-filter-rule-editor.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseFilterRuleEditorComponent {

  rule = input.required<ReleaseFilterRule>();
  fields = input.required<ReleaseFilterFieldInfo[]>();

  saved = output<ReleaseFilterRule>();
  cancelled = output<void>();

  protected readonly ReleaseFilterField = ReleaseFilterField;
  protected readonly ReleaseFilterFieldType = ReleaseFilterFieldType;
  protected readonly ReleaseFilterAction = ReleaseFilterAction;
  protected readonly providers = InUseProviders;
  protected readonly actions = [ReleaseFilterAction.Reject, ReleaseFilterAction.Score];

  protected draft = linkedSignal(() => ({...this.rule()}));

  protected readonly fieldInfo = computed(() =>
    this.fields().find(f => f.field === this.draft().field));
  protected readonly operators = computed(() => this.fieldInfo()?.operators ?? []);
  protected readonly fieldType = computed(() => this.fieldInfo()?.type ?? ReleaseFilterFieldType.Text);
  protected readonly valid = computed(() => this.draft().value.trim().length > 0);

  protected setField(value: string) {
    const field = Number(value) as ReleaseFilterField;
    const info = this.fields().find(f => f.field === field);
    if (!info) return;

    this.draft.update(d => {
      const typeChanged = this.fieldType() !== info.type;
      const operator = info.operators.includes(d.operator) ? d.operator : info.operators[0];
      const next = typeChanged ? '' : d.value;

      return {...d, field, operator, value: next};
    });
  }

  protected setOperator(value: string) {
    this.draft.update(d => ({...d, operator: Number(value) as ReleaseFilterOperator}));
  }

  protected setValue(value: string) {
    this.draft.update(d => ({...d, value}));
  }

  protected setName(name: string) {
    this.draft.update(d => ({...d, name}));
  }

  protected setAction(action: ReleaseFilterAction) {
    this.draft.update(d => ({...d, action}));
  }

  protected setScore(value: string) {
    this.draft.update(d => ({...d, score: Number(value) || 0}));
  }

  protected setProvider(value: string) {
    this.draft.update(d => ({...d, provider: value === '' ? null : Number(value) as Provider}));
  }

  protected save() {
    if (!this.valid()) return;
    this.saved.emit(this.draft());
  }
}
