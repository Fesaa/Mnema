import {DestroyRef, Directive, ElementRef, inject} from '@angular/core';
import {provideVirtualScrollerOptions, VirtualScrollerComponent} from "@kareadita/ngx-virtual-scroller";

/**
 * Makes a virtual scroller scroll with the page, instead of on its own
 *
 * ```html
 * <virtual-scroller appPageScroll #scroll [items]="items">
 *   @for (item of scroll.viewPortItems; track item.id) { }
 * </virtual-scroller>
 * ```
 */
@Directive({
  selector: 'virtual-scroller[appPageScroll]',
  // Overflow on the page itself stops modals from locking its scroll
  providers: [provideVirtualScrollerOptions({modifyOverflowStyleOfParentScroll: false})],
})
export class PageScrollDirective {

  constructor() {
    const scroller = inject(VirtualScrollerComponent);
    const element = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

    scroller.parentScroll = scroller.window;

    scroller.compareItems = (a, b) => a === b || (a?.id !== undefined && a.id === b?.id);

    let width: number | undefined;
    const observer = new ResizeObserver(() => {
      const previous = width;
      width = element.offsetWidth;

      if (previous !== undefined && previous !== width) {
        scroller.invalidateAllCachedMeasurements();
      }
    });

    observer.observe(element);
    inject(DestroyRef).onDestroy(() => observer.disconnect());
  }

}
