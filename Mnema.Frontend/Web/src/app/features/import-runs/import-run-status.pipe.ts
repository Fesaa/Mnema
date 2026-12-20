import {Pipe, PipeTransform} from '@angular/core';
import {ImportRunStatus} from "@mnema/_models/import-runs/import-run";
import {translate} from "@jsverse/transloco";

@Pipe({
  name: 'importRunStatus',
})
export class ImportRunStatusPipe implements PipeTransform {

  transform(value: ImportRunStatus): string {
    switch (value) {
      case ImportRunStatus.Queued:
        return translate('pipes.import-run-status-pipe.Queued');
      case ImportRunStatus.Started:
        return translate('pipes.import-run-status-pipe.Started');
      case ImportRunStatus.Finished:
        return translate('pipes.import-run-status-pipe.Finished');
      case ImportRunStatus.Failed:
        return translate('pipes.import-run-status-pipe.Failed');

    }
  }

}
