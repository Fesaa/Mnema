import {ChangeDetectionStrategy, Component, input, model, output, signal} from '@angular/core';
import {FormValueControl} from '@angular/forms/signals';
import {TranslocoDirective} from '@jsverse/transloco';

@Component({
  selector: 'app-pill-input',
  imports: [TranslocoDirective],
  templateUrl: './pill-input.component.html',
  styleUrl: './pill-input.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PillInputComponent implements FormValueControl<string[]> {

  value = model<string[]>([]);
  touch = output<void>();
  inputId = input<string>();
  disabled = input(false);
  ariaLabel = input<string>();
  suggestions = input<string[]>([]);

  protected draft = signal('');

  protected onKeydown(event: KeyboardEvent) {
    if (event.key === 'Enter' || event.key === ',') {
      event.preventDefault();
      this.commit();
      return;
    }

    if (event.key === 'Backspace' && this.draft().length === 0 && this.value().length > 0) {
      this.value.update(values => values.slice(0, -1));
    }
  }

  protected commit() {
    const added = this.draft().split(',').map(v => v.trim()).filter(v => v.length > 0);
    this.draft.set('');

    const fresh = added.filter(v => !this.value().includes(v));
    if (fresh.length === 0) return;

    this.value.update(values => [...values, ...fresh]);
  }

  protected remove(index: number) {
    this.value.update(values => values.filter((_, i) => i !== index));
  }
}
