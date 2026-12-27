import {
  Component,
  computed,
  ContentChild,
  contentChild,
  DestroyRef,
  effect,
  ElementRef,
  EventEmitter,
  inject,
  input,
  linkedSignal,
  OnInit,
  Output,
  signal,
  TemplateRef,
  viewChild
} from '@angular/core';
import {DecimalPipe, NgTemplateOutlet} from "@angular/common";
import {TranslocoDirective} from "@jsverse/transloco";
import {EMPTY_PAGE, PagedList} from "@mnema/_models/common/paged-list";
import {catchError, EMPTY, finalize, map, Observable, Subscription, tap} from "rxjs";
import {ToastService} from "../../../_services/toast.service";
import {DisplayPreferencesService} from "@mnema/_services/display-preferences.service";
import {LoadingSpinnerComponent} from "../loading-spinner/loading-spinner.component";

export type PageLoader<T> = (pageNumber: number, pageSize: number) => Observable<PagedList<T>>;

const LOAD_AHEAD_PX = 600;

@Component({
  selector: 'app-paginator',
  imports: [
    NgTemplateOutlet,
    DecimalPipe,
    TranslocoDirective,
    LoadingSpinnerComponent,
  ],
  templateUrl: './paginator.component.html',
  styleUrl: './paginator.component.scss',
  host: {
    '(document:keydown)': 'onKeydown($event)',
  },
})
export class PaginatorComponent<T> implements OnInit {

  private readonly toastService = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly elementRef = inject(ElementRef);
  private readonly displayPreferences = inject(DisplayPreferencesService);

  @ContentChild("items") itemsTemplate?: TemplateRef<any>;
  emptyTemplate = contentChild<TemplateRef<any>>('empty');

  pageLoader = input.required<PageLoader<T>>();
  pageSize = input(20);
  startPage = input(0);
  simplePagination = input(false);
  handleEmpty = input(true);
  keyboardNavigation = input(true);
  supportInfiniteScroll = input(false);

  noResultsKey = input<string | null>('common.no-results');
  successKey = input<string | null>(null);
  hideOnLoading = input(false);
  dimOnLoading = input(false);

  reloader = input<EventEmitter<void>>(new EventEmitter());

  pagedList = signal<PagedList<T>>(EMPTY_PAGE);
  loading = signal(false);
  loadedOnce = signal(false);
  protected loadingMore = signal(false);
  protected loadMoreFailed = signal(false);
  protected showBackToTop = signal(false);
  private busy = signal(false);

  protected infinite = computed(() => this.supportInfiniteScroll() && this.displayPreferences.infiniteScroll());
  totalPages = computed(() => this.pagedList().totalPages);

  currentPage = computed(() => this.pagedList().currentPage);
  currentPageDisplay = computed(() => this.currentPage() + 1);

  private hasMore = computed(() => this.infinite() && this.currentPage() + 1 < this.totalPages());
  private listEnd = viewChild<ElementRef<HTMLElement>>('listEnd');

  showPaginationControls = computed(() => !this.infinite() && this.totalPages() > 1
    && !(this.loading() && (this.hideOnLoading() || (this.dimOnLoading() && !this.loadedOnce()))));
  showSpinner = computed(() => this.loading()
    && (this.hideOnLoading() || (this.dimOnLoading() && !this.loadedOnce())))

  visiblePages = computed(() => {
    const total = this.totalPages();
    const current = this.currentPageDisplay(); // Use 1-based for display calculations
    const maxVisible = 10;

    if (total <= maxVisible) {
      return Array.from({ length: total }, (_, i) => i + 1);
    }

    const pages: (number | string)[] = [];
    pages.push(1);

    const sidePages = Math.floor((maxVisible - 2) / 2);

    let start = Math.max(2, current - sidePages);
    let end = Math.min(total - 1, current + sidePages);

    if (current <= sidePages + 2) {
      end = Math.min(total - 1, maxVisible - 1);
      start = 2;
    }

    if (current >= total - sidePages - 1) {
      start = Math.max(2, total - maxVisible + 2);
      end = total - 1;
    }

    if (start > 2) {
      pages.push('...');
    }

    for (let i = start; i <= end; i++) {
      pages.push(i);
    }

    if (end < total - 1) {
      pages.push('...');
    }

    if (total > 1) {
      pages.push(total);
    }

    return pages;
  });

  items = linkedSignal(() => this.pagedList().items);

  @Output() currentItems = new EventEmitter<T[]>();
  @Output() noResults = new EventEmitter<void>();

  constructor() {
    effect(() => {
      this.currentItems.emit(this.items());
    });

    // Reload from start when page loader changes
    effect(() => {
      this.pageLoader();
      this.loadPage(this.infinite() ? 0 : this.startPage());
    });

    // An observer only reports changes, a new one per load is needed when the end is still in view after it
    effect(onCleanup => {
      const listEnd = this.listEnd()?.nativeElement;
      if (!listEnd || !this.hasMore() || this.busy() || this.loadMoreFailed()) return;

      const observer = new IntersectionObserver(entries => {
        if (entries.some(e => e.isIntersecting)) this.loadMore();
      }, {rootMargin: `0px 0px ${LOAD_AHEAD_PX}px 0px`});

      observer.observe(listEnd);
      onCleanup(() => observer.disconnect());
    });

    // Not a host listener, those run change detection on every scroll event
    effect(onCleanup => {
      if (!this.infinite()) return;

      const update = () => this.showBackToTop.set(window.scrollY > window.innerHeight);
      update();

      window.addEventListener('scroll', update, {passive: true});
      onCleanup(() => {
        window.removeEventListener('scroll', update);
        this.showBackToTop.set(false);
      });
    });
  }

  private active?: Subscription;

  ngOnInit() {
    this.destroyRef.onDestroy(() => this.active?.unsubscribe());

    this.reloader().pipe(
      tap(() => this.infinite() ? this.reloadLoadedPages() : this.loadPage(this.currentPage(), true)),
    ).subscribe();
  }

  // A silent load keeps the current items on screen (no spinner), preserving scroll position
  private loadPage(pageNumber: number, silent = false) {
    this.active?.unsubscribe();
    this.busy.set(true);
    this.loadMoreFailed.set(false);

    if (!silent) {
      this.loading.set(true);
    }

    this.active = this.pageLoader()(pageNumber, this.pageSize()).pipe(
      catchError(() => {
        this.noResults.emit();
        return EMPTY;
      }),
      finalize(() => {
        this.busy.set(false);
        if (!silent) {
          this.loading.set(false);
        }
      }),
    ).subscribe(pagedList => {
      this.loadedOnce.set(true);

      // Current page is removed
      if (pagedList.items.length === 0 && pagedList.totalCount > 0 && pageNumber > 0 && pagedList.totalPages > 0
        && pageNumber >= pagedList.totalPages) {
        this.loadPage(pagedList.totalPages - 1, silent);
        return;
      }

      const noResultKey = this.noResultsKey();
      const successKey = this.successKey();

      if (pagedList.totalCount === 0 && noResultKey) {
        this.toastService.errorLoco(noResultKey);
        this.noResults.emit();
      } else if (pagedList.totalCount > 0 && successKey && pagedList.currentPage === 0) {
        this.toastService.successLoco(successKey, {}, { amount: pagedList.totalCount});
      }

      this.pagedList.set(pagedList);
    });
  }

  protected loadMore() {
    if (this.busy() || !this.hasMore()) return;

    this.busy.set(true);
    this.loadingMore.set(true);
    this.loadMoreFailed.set(false);

    this.active = this.pageLoader()(this.currentPage() + 1, this.pageSize()).pipe(
      catchError(() => {
        this.loadMoreFailed.set(true);
        return EMPTY;
      }),
      finalize(() => {
        this.busy.set(false);
        this.loadingMore.set(false);
      }),
    ).subscribe(next => {
      const loaded = this.pagedList();
      const ids = new Set(loaded.items.map(itemId));

      this.pagedList.set({...next, items: [...loaded.items, ...next.items.filter(item => !ids.has(itemId(item)))]});

      // Added or removed items move others between pages, which would skip them
      if (next.totalCount !== loaded.totalCount) {
        this.reloadLoadedPages();
      }
    });
  }

  protected backToTop() {
    const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    window.scrollTo({top: 0, behavior: reduceMotion ? 'instant' : 'smooth'});
  }

  private reloadLoadedPages() {
    const pageSize = this.pageSize();
    const loadedPages = this.currentPage() + 1;

    this.active?.unsubscribe();
    this.busy.set(true);
    this.loadMoreFailed.set(false);

    this.active = this.pageLoader()(0, loadedPages * pageSize).pipe(
      map(list => {
        const totalPages = Math.ceil(list.totalCount / pageSize);
        return {...list, pageSize, totalPages, currentPage: Math.max(Math.min(loadedPages, totalPages) - 1, 0)};
      }),
      catchError(() => EMPTY),
      finalize(() => this.busy.set(false)),
    ).subscribe(list => {
      this.loadedOnce.set(true);
      this.pagedList.set(list);
    });
  }

  private static readonly INTERACTIVE_SELECTOR =
    'input:not([type="checkbox"]), textarea, select, [contenteditable=""], [contenteditable="true"], '
    + '[role="tab"], [role="slider"], [role="radio"], [role="menuitem"], [role="option"], [role="listbox"]';

  protected onKeydown(event: KeyboardEvent): void {
    if (!this.keyboardNavigation() || event.defaultPrevented || event.repeat) return;
    if (event.ctrlKey || event.metaKey || event.altKey || event.shiftKey) return;
    if (!this.showPaginationControls()) return;

    const target = event.target as HTMLElement | null;
    if (target?.closest?.(PaginatorComponent.INTERACTIVE_SELECTOR)) return;

    // When a modal is open, only the paginator inside it may react
    const modal = document.querySelector('ngb-modal-window');
    if (modal && !modal.contains(this.elementRef.nativeElement)) return;

    switch (event.key) {
      case 'ArrowLeft':
        this.prevPage();
        break;
      case 'ArrowRight':
        this.nextPage();
        break;
      default:
        return;
    }

    event.preventDefault();
  }

  // Accept 1-based page number from UI, convert to 0-based for backend
  goToPage(pageDisplay: number | string): void {
    if (typeof pageDisplay === 'string') return;

    const pageZeroBased = pageDisplay - 1;

    if (pageZeroBased >= 0 && pageZeroBased < this.totalPages()) {
      this.loadPage(pageZeroBased);
    }
  }

  nextPage(): void {
    const nextPage = this.currentPage() + 1;
    if (nextPage < this.totalPages()) {
      this.loadPage(nextPage);
    }
  }

  prevPage(): void {
    const prevPage = this.currentPage() - 1;
    if (prevPage >= 0) {
      this.loadPage(prevPage);
    }
  }
}

function itemId(item: unknown): unknown {
  return (item as {id: unknown}).id;
}
