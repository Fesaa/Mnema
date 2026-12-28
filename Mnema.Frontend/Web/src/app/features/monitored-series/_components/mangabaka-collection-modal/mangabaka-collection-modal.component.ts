import {ChangeDetectionStrategy, Component, inject, model, OnInit, signal} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbActiveModal} from '@ng-bootstrap/ng-bootstrap';
import {MonitoredSeriesService} from '@mnema/features/monitored-series/monitored-series.service';
import {MetadataService} from '@mnema/features/monitored-series/metadata.service';
import {ToastService} from '@mnema/_services/toast.service';
import {catchError, of, tap} from 'rxjs';
import {MangabakaCollection} from "@mnema/_models/monitored-series/metadata";
import {MonitoredSeries} from "@mnema/_models/monitored-series/monitored-series";

const NO_COLLECTION = 'none';

@Component({
  selector: 'app-mangabaka-collection-modal',
  imports: [
    TranslocoDirective
  ],
  templateUrl: './mangabaka-collection-modal.component.html',
  styleUrl: './mangabaka-collection-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class MangabakaCollectionModalComponent implements OnInit {

  private readonly modal = inject(NgbActiveModal);
  private readonly metadataService = inject(MetadataService);
  private readonly monitoredSeriesService = inject(MonitoredSeriesService);
  private readonly toastService = inject(ToastService);

  series = model.required<MonitoredSeries>();

  collections = signal<MangabakaCollection[]>([]);
  loading = signal(true);
  saving = signal(false);
  selectedCollectionId = signal('');

  protected readonly noCollection = NO_COLLECTION;

  ngOnInit(): void {
    const series = this.series();
    this.selectedCollectionId.set(series.mangaBakaCollectionId ?? '');

    this.metadataService.getCollections(series.mangaBakaId).pipe(
      tap(collections => {
        this.collections.set(collections);

        if (this.selectedCollectionId() !== NO_COLLECTION && !collections.some(c => c.id === this.selectedCollectionId())) {
          this.selectedCollectionId.set('');
        }
      }),
      catchError(() => of([] as MangabakaCollection[])),
      tap(() => this.loading.set(false)),
    ).subscribe();
  }

  collectionLabel(collection: MangabakaCollection): string {
    const parts = [
      collection.title ?? collection.id,
      collection.publisherName,
      [collection.type, collection.medium, collection.languageIso].filter(p => !!p).join(' / '),
      `${collection.countMain + collection.countExtra + collection.countOther}`,
    ];

    return parts.filter(p => !!p).join(' — ');
  }

  close() {
    this.modal.dismiss();
  }

  save() {
    const series = {...this.series(), mangaBakaCollectionId: this.selectedCollectionId()};

    this.saving.set(true);

    this.monitoredSeriesService.update(series).pipe(
      tap(() => this.toastService.successLoco('series.mangabaka-collection-modal.toasts.success', {name: series.title})),
      tap(() => this.modal.close(series)),
      catchError(err => {
        this.toastService.errorLoco('series.mangabaka-collection-modal.toasts.error', {name: series.title}, {msg: err.error?.message ?? ''});
        return of(null);
      }),
      tap(() => this.saving.set(false)),
    ).subscribe();
  }

}
