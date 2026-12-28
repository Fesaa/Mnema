import {ChangeDetectionStrategy, Component, computed, inject, model, OnInit, signal} from '@angular/core';
import {ToastService} from "@mnema/_services/toast.service";
import {TranslocoDirective} from "@jsverse/transloco";
import {GenericFormComponent} from "@mnema/generic-form/generic-form.component";
import {SaveBarComponent} from "@mnema/shared/form/save-bar/save-bar.component";
import {MonitoredSeriesService} from "@mnema/features/monitored-series/monitored-series.service";
import {NgbActiveModal, NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {createGenericForm} from "@mnema/generic-form/generic-form";
import {FormDefinition} from "@mnema/_models/generic-form/form";
import {catchError, EMPTY, forkJoin, tap} from "rxjs";
import {Router} from "@angular/router";
import {canSearchForMissing, MonitoredSeries} from "@mnema/_models/monitored-series/monitored-series";
import {FormService} from "@mnema/_services/form.service";

type SeriesForm = Pick<MonitoredSeries, 'title' | 'titleOverride' | 'validTitles' | 'baseDir' | 'provider' | 'format'
  | 'contentFormat' | 'hardcoverId' | 'mangaBakaId' | 'externalId' | 'metadata'>;

@Component({
  selector: 'app-edit-monitored-series-modal',
  imports: [
    TranslocoDirective,
    GenericFormComponent,
    SaveBarComponent,
    NgbTooltip,
  ],
  templateUrl: './edit-monitored-series-modal.component.html',
  styleUrl: './edit-monitored-series-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EditMonitoredSeriesModalComponent implements OnInit {

  private readonly toastService = inject(ToastService);
  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly formService = inject(FormService);
  private readonly modal = inject(NgbActiveModal);
  private readonly router = inject(Router);

  series = model.required<MonitoredSeries>();
  /**
   * Can we set to false if the caller wants to handle the callback with the new MonitoredSeries object themselves
   */
  submitOnClose = model(true);

  activeTab = signal<'general' | 'metadata' | 'advanced'>('general');
  saving = signal(false);

  formDefinition = signal<FormDefinition | undefined>(undefined);
  metadataFormDefinition = signal<FormDefinition | undefined>(undefined);

  protected readonly form = createGenericForm<SeriesForm>({
    controls: () => {
      const general = this.formDefinition();
      const metadata = this.metadataFormDefinition();
      if (general && metadata) {
        return [...general.controls, ...metadata.controls];
      }
      return undefined;
    },
    source: () => this.series(),
  });

  searchForMissing = signal(false);
  protected readonly canSearch = computed(() => {
    const series = {...this.series(), ...this.form.value()};
    return series.id === '' && canSearchForMissing(series);
  });

  ngOnInit(): void {
    forkJoin([
      this.formService.getMonitoredSeriesForm(),
      this.formService.getMonitoredSeriesMetadataForm(this.series().provider)
    ]).pipe(
      tap(([form, mForm]) => {
        this.formDefinition.set(form);
        this.metadataFormDefinition.set(mForm);
      }),
    ).subscribe();
  }

  close() {
    this.modal.dismiss();
  }

  save() {
    const seriesValue = {
      ...this.series(),
      ...this.form.value(),
      searchForMissing: this.canSearch() && this.searchForMissing(),
    };

    if (!seriesValue.metadata)
      seriesValue.metadata = {};

    if (!this.submitOnClose()) {
      this.modal.close(seriesValue);
      return;
    }

    const action$ = this.series().id === ''
      ? this.monitoredSeriesService.new(seriesValue)
      : this.monitoredSeriesService.update(seriesValue);

    const kind = this.series().id === '' ? 'new' : 'update';

    this.saving.set(true);

    action$.pipe(
      tap(() => this.saving.set(false)),
      tap(monitoredSeriesId => {
        const toast = this.toastService.successLoco(`series.list.toasts.${kind}.success`, {name: seriesValue.title});
        toast.onTap.subscribe(() => this.router.navigateByUrl('/monitored-series-detail/' + monitoredSeriesId).catch(console.error));

        this.modal.close(monitoredSeriesId);
      }),
      catchError(err => {
        this.toastService.errorLoco(`series.list.toasts.${kind}.error`, {name: seriesValue.title}, {msg: err.error.message});
        this.modal.close();

        return EMPTY;
      })
    ).subscribe();
  }

}
