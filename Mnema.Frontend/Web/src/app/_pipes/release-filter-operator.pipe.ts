import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {ReleaseFilterOperator} from '../_models/release-filter';

@Pipe({
  name: 'releaseFilterOperator'
})
export class ReleaseFilterOperatorPipe implements PipeTransform {

  private readonly translocoService = inject(TranslocoService);

  transform(value: ReleaseFilterOperator): string {
    return this.translocoService.translate('release-filter-operator-pipe.' + ReleaseFilterOperator[value]);
  }

}
