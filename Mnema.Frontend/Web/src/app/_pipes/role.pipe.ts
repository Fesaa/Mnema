import {Pipe, PipeTransform} from '@angular/core';
import {Role} from "@mnema/_models/user/user";
import {translate} from "@jsverse/transloco";

@Pipe({
  name: 'role'
})
export class RolePipe implements PipeTransform {

  transform(value: Role): string {
    return translate('pipes.role-pipe.'+value);
  }

}
