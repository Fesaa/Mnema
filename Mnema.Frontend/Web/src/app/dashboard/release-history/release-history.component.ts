import {ChangeDetectionStrategy, Component, computed, EventEmitter, inject, signal} from '@angular/core';
import {toObservable, toSignal} from "@angular/core/rxjs-interop";
import {TranslocoDirective} from "@jsverse/transloco";
import {catchError, combineLatest, EMPTY, startWith, switchMap} from "rxjs";
import {PageLoader, PaginatorComponent} from "@mnema/shared/_component/paginator/paginator.component";
import {ReleasesService} from "@mnema/dashboard/release-history/releases.service";
import {
  ReleaseDetailsModalComponent
} from "@mnema/dashboard/release-history/release-details-modal/release-details-modal.component";
import {dayLabel, stateKey, statePill, utcToLocal} from "@mnema/dashboard/release-history/release-labels";
import {AcquiredRelease, AcquisitionState} from "@mnema/_models/dashboard/release";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {ModalService} from "@mnema/_services/modal.service";
import {debounce, form, FormField} from "@angular/forms/signals";
import {ProviderNamePipe} from "@mnema/_pipes/provider-name.pipe";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";

type ReleaseDay = {
  day: string;
  label: string;
  releases: AcquiredRelease[];
};

@Component({
  selector: 'app-release-history',
  imports: [
    TranslocoDirective,
    PaginatorComponent,
    FormField,
    ProviderNamePipe,
    UtcToLocalTimePipe,
  ],
  templateUrl: './release-history.component.html',
  styleUrl: './release-history.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseHistoryComponent {

  private readonly releasesService = inject(ReleasesService);
  private readonly modalService = inject(ModalService);

  protected readonly stateKey = stateKey;
  protected readonly statePill = statePill;

  private readonly query = signal('');
  protected readonly queryForm = form(this.query, schemaPath => {
    debounce(schemaPath, 200);
  });
  protected readonly state = signal<AcquisitionState | null>(null);
  protected readonly filtered = computed(() => this.query() !== '' || this.state() !== null);

  protected readonly pageReloader = new EventEmitter<void>();
  protected readonly pageLoader = computed<PageLoader<AcquiredRelease>>(() => {
    const query = this.query();
    const state = this.state();

    return (pageNumber: number, pageSize: number) =>
      this.releasesService.getReleases(pageNumber, pageSize, query, state);
  });

  private readonly counts = toSignal(
    combineLatest([toObservable(this.query), this.pageReloader.pipe(startWith(undefined))]).pipe(
      switchMap(([query]) => this.releasesService.getStateCounts(query).pipe(catchError(() => EMPTY))),
    ),
    {initialValue: []}
  );

  protected readonly filters = computed(() => {
    const counts = new Map(this.counts().map(c => [c.state, c.count]));
    const states = [AcquisitionState.Pending, AcquisitionState.Imported, AcquisitionState.Failed, AcquisitionState.Cancelled];

    return [
      {state: null, key: 'all', count: this.counts().reduce((total, c) => total + c.count, 0)},
      ...states.map(state => ({state, key: AcquisitionState[state], count: counts.get(state) ?? 0})),
    ];
  });

  protected groupByDay(releases: AcquiredRelease[]): ReleaseDay[] {
    const days: ReleaseDay[] = [];

    for (const release of releases) {
      const date = utcToLocal(release.createdUtc);
      const day = date.toISODate() ?? '';
      const current = days[days.length - 1];

      if (current?.day === day) {
        current.releases.push(release);
      } else {
        days.push({day, label: dayLabel(date), releases: [release]});
      }
    }

    return days;
  }

  protected openDetails(release: AcquiredRelease) {
    const [modal, component] = this.modalService.open(ReleaseDetailsModalComponent, {
      ...DefaultModalOptions,
      fullscreen: 'lg',
      ariaLabelledBy: 'release-details-title',
    });
    component.release.set(release);

    this.modalService.onClose$(modal).subscribe(() => this.pageReloader.emit());
  }
}
