import {
  DestroyRef,
  Directive,
  effect,
  HostListener,
  inject,
  Injector,
  input,
  OnInit,
  Renderer2,
  runInInjectionContext,
  signal,
  WritableSignal
} from '@angular/core';
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {TranslocoService} from "@jsverse/transloco";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {localStorageSignal} from "@mnema/shared/signals";

const DAY_IN_MS = 24 * 60 * 60 * 1000;

/**
 * Put on a button to let the user permanently dismiss another element. The choice is remembered in local storage.
 *
 * ```html
 * <div #warning class="alert alert-warning">
 *   <button type="button" class="btn-close" appDismiss="my-warning-dismissed" [dismissTarget]="warning"></button>
 * </div>
 * ```
 *
 * Set `dismissTtlDays` to make the target come back after that many days.
 */
@Directive({
  selector: 'button[appDismiss]',
  hostDirectives: [NgbTooltip],
})
export class DismissDirective implements OnInit {

  private readonly renderer = inject(Renderer2);
  private readonly injector = inject(Injector);
  private readonly tooltip = inject(NgbTooltip);
  private readonly transloco = inject(TranslocoService);
  private readonly destroyRef = inject(DestroyRef);

  /**
   * Local storage key, must be unique per dismissible element and not change
   */
  readonly appDismiss = input.required<string>();
  /**
   * The element to hide
   */
  readonly dismissTarget = input.required<HTMLElement>();
  /**
   * Optional, amount of days after which the element comes back. Dismissed forever when not set
   */
  readonly dismissTtlDays = input<number | undefined>(undefined);

  /**
   * Timestamp (ms) of the dismissal, null if not dismissed
   */
  private dismissedAt: WritableSignal<number | null> = signal(null);

  ngOnInit() {
    const ttl = this.dismissTtlDays();
    const tooltip$ = ttl === undefined
      ? this.transloco.selectTranslate('common.dismiss')
      : this.transloco.selectTranslate('common.dismiss-ttl', {ttl});
    tooltip$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(text => this.tooltip.ngbTooltip = text);

    // Needs the input, so can't be created as a field
    this.dismissedAt = runInInjectionContext(this.injector, () => localStorageSignal<number | null>(this.appDismiss(), null));

    this.dismissedAt.update(at => {
      if (at === null) return null;

      const ttl = this.dismissTtlDays();
      return ttl !== undefined && Date.now() - at > ttl * DAY_IN_MS ? null : at;
    });

    runInInjectionContext(this.injector, () => effect(() => {
      if (this.dismissedAt() === null) return;

      const target = this.dismissTarget();
      this.renderer.removeChild(this.renderer.parentNode(target), target);
    }));
  }

  @HostListener('click')
  dismiss() {
    this.dismissedAt.set(Date.now());
  }
}
