import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {ReleaseFilterAction} from '../_models/release-filter';

@Pipe({
  name: 'releaseFilterAction'
})
export class ReleaseFilterActionPipe implements PipeTransform {

  private readonly translocoService = inject(TranslocoService);

  transform(value: ReleaseFilterAction): string {
    return this.translocoService.translate('release-filter-action-pipe.' + ReleaseFilterAction[value]);
  }

}
