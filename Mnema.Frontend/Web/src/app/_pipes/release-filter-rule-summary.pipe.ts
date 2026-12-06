import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {ReleaseFilterRule} from '../_models/release-filter';
import {ReleaseFilterFieldPipe} from './release-filter-field.pipe';
import {ReleaseFilterOperatorPipe} from './release-filter-operator.pipe';

@Pipe({
  name: 'releaseFilterRuleSummary'
})
export class ReleaseFilterRuleSummaryPipe implements PipeTransform {

  private readonly translocoService = inject(TranslocoService);
  private readonly fieldPipe = new ReleaseFilterFieldPipe();
  private readonly operatorPipe = new ReleaseFilterOperatorPipe();

  transform(rule: Pick<ReleaseFilterRule, 'field' | 'operator' | 'value'>): string {
    return this.translocoService.translate('release-filter-rule-summary-pipe.condition', {
      field: this.fieldPipe.transform(rule.field),
      operator: this.operatorPipe.transform(rule.operator),
      value: rule.value,
    });
  }

}
