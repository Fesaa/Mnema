import {ChangeDetectionStrategy, Component, computed, inject, signal} from '@angular/core';
import {DecimalPipe} from "@angular/common";
import {toObservable, toSignal} from "@angular/core/rxjs-interop";
import {debounce, form, FormField} from "@angular/forms/signals";
import {RouterLink} from "@angular/router";
import {TranslocoDirective} from "@jsverse/transloco";
import {catchError, EMPTY, switchMap} from "rxjs";
import {PageLoader, PaginatorComponent} from "@mnema/shared/_component/paginator/paginator.component";
import {ChapterPurchasesService} from "@mnema/dashboard/chapter-purchases/chapter-purchases.service";
import {ChapterPurchase, ChapterPurchaseState} from "@mnema/_models/dashboard/chapter-purchase";
import {ImageComponent} from "@mnema/shared/_component/image/image.component";
import {ProviderNamePipe} from "@mnema/_pipes/provider-name.pipe";
import {SubscriptionExternalUrlPipe} from "@mnema/_pipes/subscription-external-url.pipe";
import {UtcToLocalTimePipe} from "@mnema/_pipes/utc-to-local.pipe";

@Component({
  selector: 'app-chapter-purchases',
  imports: [
    TranslocoDirective,
    PaginatorComponent,
    FormField,
    RouterLink,
    ImageComponent,
    DecimalPipe,
    ProviderNamePipe,
    SubscriptionExternalUrlPipe,
    UtcToLocalTimePipe,
  ],
  templateUrl: './chapter-purchases.component.html',
  styleUrl: './chapter-purchases.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ChapterPurchasesComponent {

  private readonly purchasesService = inject(ChapterPurchasesService);

  protected readonly ChapterPurchaseState = ChapterPurchaseState;

  private readonly query = signal('');
  protected readonly queryForm = form(this.query, schemaPath => {
    debounce(schemaPath, 200);
  });
  protected readonly state = signal<ChapterPurchaseState | null>(null);
  protected readonly filtered = computed(() => this.query() !== '' || this.state() !== null);

  protected readonly pageLoader = computed<PageLoader<ChapterPurchase>>(() => {
    const query = this.query();
    const state = this.state();

    return (pageNumber: number, pageSize: number) =>
      this.purchasesService.getPurchases(pageNumber, pageSize, query, state);
  });

  private readonly counts = toSignal(
    toObservable(this.query).pipe(
      switchMap(query => this.purchasesService.getStateCounts(query).pipe(catchError(() => EMPTY))),
    ),
    {initialValue: []}
  );

  protected readonly filters = computed(() => {
    const counts = new Map(this.counts().map(c => [c.state, c.count]));
    // Rare, only take up space when there are any
    const rare = [ChapterPurchaseState.AlreadyUnlocked, ChapterPurchaseState.Pending]
      .filter(state => counts.has(state) || this.state() === state);

    return [
      {state: null, key: 'all', count: this.counts().reduce((total, c) => total + c.count, 0)},
      ...[ChapterPurchaseState.Bought, ChapterPurchaseState.NotBought, ...rare]
        .map(state => ({state, key: ChapterPurchaseState[state], count: counts.get(state) ?? 0})),
    ];
  });

  protected statePill(state: ChapterPurchaseState) {
    switch (state) {
      case ChapterPurchaseState.Pending:
        return 'warning';
      case ChapterPurchaseState.Bought:
        return 'success';
      case ChapterPurchaseState.NotBought:
        return 'danger';
      case ChapterPurchaseState.AlreadyUnlocked:
        return 'muted';
    }
  }
}
