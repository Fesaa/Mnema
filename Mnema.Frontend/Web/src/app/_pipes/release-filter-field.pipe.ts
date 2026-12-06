import {inject, Pipe, PipeTransform} from '@angular/core';
import {TranslocoService} from '@jsverse/transloco';
import {ReleaseFilterField} from '../_models/release-filter';

@Pipe({
  name: 'releaseFilterField'
})
export class ReleaseFilterFieldPipe implements PipeTransform {

  private readonly translocoService = inject(TranslocoService);

  transform(value: ReleaseFilterField): string {
    return this.translocoService.translate('release-filter-field-pipe.' + ReleaseFilterField[value]);
  }

}
