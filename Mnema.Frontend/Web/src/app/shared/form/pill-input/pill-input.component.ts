import {ChangeDetectionStrategy, Component, input, model, signal} from '@angular/core';
import {TranslocoDirective} from '@jsverse/transloco';

@Component({
  selector: 'app-pill-input',
  imports: [TranslocoDirective],
  templateUrl: './pill-input.component.html',
  styleUrl: './pill-input.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PillInputComponent {

  values = model.required<string[]>();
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

    if (event.key === 'Backspace' && this.draft().length === 0 && this.values().length > 0) {
      this.values.update(values => values.slice(0, -1));
    }
  }

  protected commit() {
    const added = this.draft().split(',').map(v => v.trim()).filter(v => v.length > 0);
    this.draft.set('');

    const fresh = added.filter(v => !this.values().includes(v));
    if (fresh.length === 0) return;

    this.values.update(values => [...values, ...fresh]);
  }

  protected remove(index: number) {
    this.values.update(values => values.filter((_, i) => i !== index));
  }
}
