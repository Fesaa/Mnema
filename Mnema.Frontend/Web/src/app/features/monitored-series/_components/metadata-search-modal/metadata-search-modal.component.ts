import {ChangeDetectionStrategy, Component, computed, DestroyRef, inject, OnInit, signal} from '@angular/core';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {FormsModule} from '@angular/forms';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbActiveModal} from '@ng-bootstrap/ng-bootstrap';
import {catchError, debounceTime, distinctUntilChanged, of, Subject, switchMap, tap} from 'rxjs';
import {
  MetadataService
} from '@mnema/features/monitored-series/metadata.service';
import {MetadataProviderPipe} from '@mnema/_pipes/metadata-provider.pipe';
import {VirtualScrollerComponent} from '@kareadita/ngx-virtual-scroller';

import {CoverDirective} from "@mnema/_directives/cover.directive";
import {MetadataProvider, MetadataSearchResult} from "@mnema/_models/monitored-series/metadata";

const ProviderSites: Record<MetadataProvider, string> = {
  [MetadataProvider.Hardcover]: 'https://hardcover.app',
  [MetadataProvider.Mangabaka]: 'https://mangabaka.org',
  [MetadataProvider.Upstream]: '',
};

/**
 * Search a metadata provider, and pick one of the results. Closes with the id of the series.
 * Use {@link MetadataService.pickSeries} to open it
 */
@Component({
  selector: 'app-metadata-search-modal',
  imports: [
    CoverDirective,FormsModule, TranslocoDirective, MetadataProviderPipe, VirtualScrollerComponent],
  templateUrl: './metadata-search-modal.component.html',
  styleUrl: './metadata-search-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MetadataSearchModalComponent implements OnInit {

  private readonly modal = inject(NgbActiveModal);
  private readonly metadataService = inject(MetadataService);
  private readonly destroyRef = inject(DestroyRef);

  provider = signal<MetadataProvider>(MetadataProvider.Mangabaka);
  query = signal('');

  protected results = signal<MetadataSearchResult[]>([]);
  protected loading = signal(false);
  protected selectedId = signal<string | null>(null);
  protected manual = signal('');

  private readonly search$ = new Subject<string>();
  private lastQuery = '';

  protected readonly site = computed(() => ProviderSites[this.provider()]);

  /**
   * Only an id typed by the user counts once they started typing
   */
  protected readonly manualId = computed(() => this.parseId(this.manual()));
  protected readonly manualInvalid = computed(() => this.manual().trim().length > 0 && this.manualId() === null);

  protected readonly chosenId = computed(() => this.manual().trim() ? this.manualId() : this.selectedId());

  ngOnInit() {
    this.search$.pipe(
      takeUntilDestroyed(this.destroyRef),
      debounceTime(300),
      distinctUntilChanged(),
      switchMap(query => this.metadataService.search(this.provider(), query, 0, 20).pipe(
        catchError(() => of(null)),
      )),
      tap(page => {
        this.results.set(page?.items ?? []);
        this.loading.set(false);
      }),
    ).subscribe();

    this.startSearch(this.query());
  }

  protected onQuery(value: string) {
    this.query.set(value);
    this.startSearch(value);
  }

  /**
   * Loading starts right away, not when the debounce fires. Otherwise the empty state flashes in between
   */
  private startSearch(value: string) {
    const query = value.trim();
    if (!query || query === this.lastQuery) return;

    this.lastQuery = query;
    this.loading.set(true);
    this.search$.next(query);
  }

  protected select(result: MetadataSearchResult) {
    this.manual.set('');
    this.selectedId.set(result.id);
  }

  /**
   * Accepts a bare id, or the url of the series (first numeric segment of the path)
   */
  private parseId(value: string): string | null {
    const trimmed = value.trim();
    if (/^\d+$/.test(trimmed)) return trimmed;

    try {
      const url = new URL(trimmed.includes('://') ? trimmed : `https://${trimmed}`);
      return url.pathname.split('/').find(segment => /^\d+$/.test(segment)) ?? null;
    } catch {
      return null;
    }
  }

  protected link() {
    const id = this.chosenId();
    if (id) this.modal.close(id);
  }

  protected close() {
    this.modal.dismiss();
  }
}
