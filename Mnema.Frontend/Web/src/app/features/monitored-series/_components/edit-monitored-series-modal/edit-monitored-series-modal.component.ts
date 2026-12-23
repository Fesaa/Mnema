import {ChangeDetectionStrategy, Component, computed, inject, model, OnInit, signal} from '@angular/core';
import {ToastService} from "@mnema/_services/toast.service";
import {FormGroup, ReactiveFormsModule} from "@angular/forms";
import {TranslocoDirective} from "@jsverse/transloco";
import {GenericFormComponent} from "@mnema/generic-form/generic-form.component";
import {SaveBarComponent} from "@mnema/shared/form/save-bar/save-bar.component";
import {MonitoredSeriesService} from "@mnema/features/monitored-series/monitored-series.service";
import {NgbActiveModal, NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {GenericFormFactoryService} from "@mnema/generic-form/generic-form-factory.service";
import {FormDefinition} from "@mnema/_models/generic-form/form";
import {asapScheduler, catchError, EMPTY, forkJoin, observeOn, tap} from "rxjs";
import {toSignal} from "@angular/core/rxjs-interop";
import {Router} from "@angular/router";
import {MonitoredSeries} from "@mnema/_models/monitored-series/monitored-series";
import {Provider} from "@mnema/_models/downloads/page";

@Component({
  selector: 'app-edit-monitored-series-modal',
  imports: [
    ReactiveFormsModule,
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
  private readonly modal = inject(NgbActiveModal);
  private readonly genericFormFactoryService = inject(GenericFormFactoryService);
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

  seriesForm = new FormGroup({});

  searchForMissing = signal(false);
  // The generic form builds its controls inside a computed, which cannot write signals
  private readonly formValue = toSignal<Partial<MonitoredSeries>>(this.seriesForm.valueChanges.pipe(observeOn(asapScheduler)));
  protected readonly canSearch = computed(() => {
    const {id, provider, externalId} = {...this.series(), ...this.formValue()};
    return id === '' && provider === Provider.NYAA && !externalId;
  });

  ngOnInit(): void {
    forkJoin([
      this.monitoredSeriesService.getForm(),
      this.monitoredSeriesService.getMetadataForm(this.series().provider)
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
      ...this.genericFormFactoryService.adjustForGenericMetadata(this.seriesForm.value),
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
