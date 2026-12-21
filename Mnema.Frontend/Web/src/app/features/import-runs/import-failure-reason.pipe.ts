import {Pipe, PipeTransform} from '@angular/core';
import {translate} from "@jsverse/transloco";
import {ImportFailureReason} from "@mnema/_models/import-runs/import-run";

/**
 * The part of the transloco keys that belongs to the reason
 */
export function importFailureReasonKey(reason: ImportFailureReason): string {
  switch (reason) {
    case ImportFailureReason.NotFound:
      return 'not-found';
    case ImportFailureReason.AlreadyHandled:
      return 'already-handled';
    case ImportFailureReason.AlreadyMonitored:
      return 'already-monitored';
    case ImportFailureReason.UnknownDirectory:
      return 'unknown-directory';
    case ImportFailureReason.MissingSeriesName:
      return 'missing-series-name';
    case ImportFailureReason.MissingProviderId:
      return 'missing-provider-id';
    case ImportFailureReason.InvalidMetadata:
      return 'invalid-metadata';
    case ImportFailureReason.Unexpected:
    default:
      return 'unexpected';
  }
}

@Pipe({
  name: 'importFailureReason',
})
export class ImportFailureReasonPipe implements PipeTransform {

  transform(value: ImportFailureReason): string {
    return translate(`pipes.import-failure-reason-pipe.${importFailureReasonKey(value)}`);
  }

}
