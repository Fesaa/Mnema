import {Pipe, PipeTransform} from '@angular/core';
import {ImportRunErrorType} from "@mnema/_models/import-runs/import-run";
import {translate} from "@jsverse/transloco";

@Pipe({
  name: 'importRunErrorType',
})
export class ImportRunErrorTypePipe implements PipeTransform {

  transform(value: ImportRunErrorType): string {
    switch (value) {
      case ImportRunErrorType.UnknownDirectory:
        return translate('pipes.import-run-error-type-pipe.unknown-directory');
      case ImportRunErrorType.GenericException:
        return translate('pipes.import-run-error-type-pipe.generic-exception');
      case ImportRunErrorType.MixedContentFormats:
        return translate('pipes.import-run-error-type-pipe.mixed-content-formats');
      case ImportRunErrorType.FailedToParseContentFormat:
        return translate('pipes.import-run-error-type-pipe.failed-to-parse-content-format');
      case ImportRunErrorType.FailedToParseSeries:
        return translate('pipes.import-run-error-type-pipe.failed-to-parse-series');
      case ImportRunErrorType.IntegrationFailure:
        return translate('pipes.import-run-error-type-pipe.integration-failure');

    }
  }

}
