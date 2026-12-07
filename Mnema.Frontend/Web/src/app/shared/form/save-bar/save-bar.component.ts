import {ChangeDetectionStrategy, Component, computed, input, output} from '@angular/core';
import {AbstractControl, FormArray, FormGroup} from '@angular/forms';
import {toObservable, toSignal} from '@angular/core/rxjs-interop';
import {asapScheduler, map, observeOn, startWith, switchMap} from 'rxjs';
import {TranslocoDirective} from '@jsverse/transloco';

type FormTally = {
  changes: number;
  errors: number;
};

@Component({
  selector: 'app-save-bar',
  imports: [TranslocoDirective],
  templateUrl: './save-bar.component.html',
  styleUrl: './save-bar.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaveBarComponent {

  form = input.required<FormGroup>();
  saving = input(false);
  pendingImport = input(false);
  inline = input(false);
  alwaysVisible = input(false);
  saveLabel = input<string>();

  save = output<void>();
  discard = output<void>();

  private readonly tally = toSignal(
    toObservable(this.form).pipe(
      // Events fired while the generic form builds its controls would write a signal inside a computed
      switchMap(form => form.events.pipe(
        observeOn(asapScheduler),
        startWith(null),
        map(() => SaveBarComponent.tally(form)),
      )),
    ),
    {initialValue: {changes: 0, errors: 0} as FormTally},
  );

  protected readonly changes = computed(() => this.tally().changes);
  protected readonly errors = computed(() => this.tally().errors);
  protected readonly visible = computed(() => this.pendingImport() || this.alwaysVisible() || this.changes() > 0);

  private static tally(control: AbstractControl): FormTally {
    if (control instanceof FormGroup || control instanceof FormArray) {
      const children = Object.values(control.controls) as AbstractControl[];
      const childTally = children.reduce<FormTally>((acc, child) => {
        const t = SaveBarComponent.tally(child);
        return {changes: acc.changes + t.changes, errors: acc.errors + t.errors};
      }, {changes: 0, errors: 0});

      // A removed array item leaves no dirty child behind, only a dirty array
      if (control instanceof FormArray && control.dirty && childTally.changes === 0) {
        return {changes: 1, errors: childTally.errors};
      }

      return childTally;
    }

    return {changes: control.dirty ? 1 : 0, errors: control.invalid ? 1 : 0};
  }
}
