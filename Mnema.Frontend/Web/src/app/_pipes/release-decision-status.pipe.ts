import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {ReleaseDecisionStatus} from '../_models/release-filter';

@Pipe({
  name: 'releaseDecisionStatus'
})
export class ReleaseDecisionStatusPipe implements PipeTransform {

  private readonly translocoService = inject(TranslocoService);

  transform(value: ReleaseDecisionStatus): string {
    return this.translocoService.translate('release-decision-status-pipe.' + ReleaseDecisionStatus[value]);
  }

}
