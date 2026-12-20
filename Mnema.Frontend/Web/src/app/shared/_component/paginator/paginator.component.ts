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
  TemplateRef
} from '@angular/core';
import {DecimalPipe, NgTemplateOutlet} from "@angular/common";
import {TranslocoDirective} from "@jsverse/transloco";
import {EMPTY_PAGE, PagedList} from "@mnema/_models/common/paged-list";
import {catchError, EMPTY, finalize, Observable, Subscription, tap} from "rxjs";
import {ToastService} from "../../../_services/toast.service";
import {LoadingSpinnerComponent} from "../loading-spinner/loading-spinner.component";

export type PageLoader<T> = (pageNumber: number, pageSize: number) => Observable<PagedList<T>>;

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

  @ContentChild("items") itemsTemplate?: TemplateRef<any>;
  emptyTemplate = contentChild<TemplateRef<any>>('empty');

  pageLoader = input.required<PageLoader<T>>();
  pageSize = input(20);
  startPage = input(0);
  simplePagination = input(false);
  handleEmpty = input(true);
  keyboardNavigation = input(true);

  noResultsKey = input<string | null>('common.no-results');
  successKey = input<string | null>(null);
  hideOnLoading = input(false);
  dimOnLoading = input(false);

  reloader = input<EventEmitter<void>>(new EventEmitter());

  pagedList = signal<PagedList<T>>(EMPTY_PAGE);
  loading = signal(false);
  loadedOnce = signal(false);
  totalPages = computed(() => this.pagedList().totalPages);

  currentPage = computed(() => this.pagedList().currentPage);
  currentPageDisplay = computed(() => this.currentPage() + 1);

  showPaginationControls = computed(() => this.totalPages() > 1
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
      this.loadPage(this.startPage());
    });
  }

  private active?: Subscription;

  ngOnInit() {
    this.destroyRef.onDestroy(() => this.active?.unsubscribe());

    this.reloader().pipe(
      tap(() => this.loadPage(this.currentPage(), true)),
    ).subscribe();
  }

  // A silent load keeps the current items on screen (no spinner), preserving scroll position
  private loadPage(pageNumber: number, silent = false) {
    this.active?.unsubscribe();

    if (!silent) {
      this.loading.set(true);
    }

    this.active = this.pageLoader()(pageNumber, this.pageSize()).pipe(
      catchError(() => {
        this.noResults.emit();
        return EMPTY;
      }),
      finalize(() => {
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
