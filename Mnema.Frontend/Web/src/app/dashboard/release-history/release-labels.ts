import {translate} from "@jsverse/transloco";
import {DateTime} from "luxon";
import {AcquiredFileState, AcquisitionState} from "@mnema/_models/dashboard/release";

// The keys are relative to downloads.page.history

export function stateKey(state: AcquisitionState) {
  return `state.${AcquisitionState[state]}`;
}

export function fileStateKey(state: AcquiredFileState) {
  return `file-state.${AcquiredFileState[state]}`;
}

export function statePill(state: AcquisitionState) {
  switch (state) {
    case AcquisitionState.Pending:
      return 'warning';
    case AcquisitionState.Imported:
      return 'success';
    case AcquisitionState.Failed:
      return 'danger';
    case AcquisitionState.Cancelled:
      return 'muted';
  }
}

export function fileStatePill(state: AcquiredFileState) {
  switch (state) {
    case AcquiredFileState.Pending:
      return 'warning';
    case AcquiredFileState.Imported:
      return 'success';
    case AcquiredFileState.Failed:
      return 'danger';
    case AcquiredFileState.Superseded:
    case AcquiredFileState.Skipped:
      return 'muted';
  }
}

export function utcToLocal(utcDate: string) {
  return DateTime.fromISO(utcDate, {zone: 'utc'}).toLocal();
}

export function dayLabel(date: DateTime): string {
  const today = DateTime.local();

  if (date.hasSame(today, 'day')) return translate('downloads.page.history.today-label');
  if (date.hasSame(today.minus({days: 1}), 'day')) return translate('downloads.page.history.yesterday-label');

  return date.setLocale(navigator.language).toLocaleString(DateTime.DATE_FULL);
}
