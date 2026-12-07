import {ChangeDetectionStrategy, Component, computed, input} from '@angular/core';
import {AbstractControl} from '@angular/forms';
import {toObservable, toSignal} from '@angular/core/rxjs-interop';
import {asapScheduler, map, observeOn, startWith, switchMap} from 'rxjs';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgTemplateOutlet} from '@angular/common';
import {SafeHtmlPipe} from '@mnema/_pipes/safe-html-pipe';
import {WikiLinkComponent} from '@mnema/shared/_component/wiki-link/wiki-link.component';

type FieldState = {
  dirty: boolean;
  errors: { key: string; value: any }[];
};

@Component({
  selector: 'app-form-field',
  imports: [
    TranslocoDirective,
    NgTemplateOutlet,
    SafeHtmlPipe,
    WikiLinkComponent,
  ],
  templateUrl: './form-field.component.html',
  styleUrl: './form-field.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FormFieldComponent {

  control = input.required<AbstractControl>();
  label = input<string>();
  help = input<string>();
  labelFor = input<string>();
  wikiLink = input<string>();
  showChanges = input(false);
  layout = input<'stack' | 'inline'>('stack');

  private readonly state = toSignal(
    toObservable(this.control).pipe(
      // Events fired while the generic form builds its controls would write a signal inside a computed
      switchMap(control => control.events.pipe(
        observeOn(asapScheduler),
        startWith(null),
        map((): FieldState => ({
          dirty: control.dirty,
          errors: Object.entries(control.errors ?? {}).map(([key, value]) => ({key, value})),
        })),
      )),
    ),
    {initialValue: {dirty: false, errors: []} as FieldState},
  );

  protected readonly changed = computed(() => this.showChanges() && this.state().dirty);
  protected readonly errors = computed(() => this.state().errors);

  protected isArray(value: unknown): value is unknown[] {
    return Array.isArray(value);
  }
}
