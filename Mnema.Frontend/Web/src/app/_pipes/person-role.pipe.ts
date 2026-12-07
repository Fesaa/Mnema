import {Pipe, PipeTransform} from '@angular/core';
import {PersonRole} from "@mnema/page/_components/series-info/_types";
import {translate} from "@jsverse/transloco";

@Pipe({
  name: 'personRole',
})
export class PersonRolePipe implements PipeTransform {

  transform(value: PersonRole): string {
    switch (value) {
      case PersonRole.Writer:
        return translate('pipes.person-role-pipe.writer');
      case PersonRole.Penciller:
        return translate('pipes.person-role-pipe.penciller');
      case PersonRole.Inker:
        return translate('pipes.person-role-pipe.inker');
      case PersonRole.Colorist:
        return translate('pipes.person-role-pipe.colorist');
      case PersonRole.Letterer:
        return translate('pipes.person-role-pipe.letterer');
      case PersonRole.CoverArtist:
        return translate('pipes.person-role-pipe.cover-artist');
      case PersonRole.Editor:
        return translate('pipes.person-role-pipe.editor');
      case PersonRole.Translator:
        return translate('pipes.person-role-pipe.translator');
      case PersonRole.Publisher:
        return translate('pipes.person-role-pipe.publisher');
      case PersonRole.Imprint:
        return translate('pipes.person-role-pipe.imprint');
      case PersonRole.Character:
        return translate('pipes.person-role-pipe.character');
    }
  }

}
