import {ChangeDetectionStrategy, Component, computed, input, model} from '@angular/core';
import {FormValueControl} from '@angular/forms/signals';
import {of} from 'rxjs';
import {FormControlOption} from '@mnema/_models/generic-form/form';
import {TypeaheadComponent, TypeaheadSettings} from '@mnema/type-ahead/typeahead.component';

@Component({
  selector: 'app-option-typeahead',
  imports: [TypeaheadComponent],
  template: `
    <app-type-ahead [settings]="settings()" [selection]="selection()" [disabled]="disabled()" (selectedData)="select($event)">
      <ng-template #optionItem let-option>{{ optionLabel()(option) }}</ng-template>
      <ng-template #badgeItem let-option>{{ optionLabel()(option) }}</ng-template>
    </app-type-ahead>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OptionTypeaheadComponent implements FormValueControl<unknown[]> {

  value = model<unknown[]>([]);
  disabled = input(false);

  inputId = input.required<string>();
  options = input<FormControlOption[]>([]);
  allowNew = input(false);
  inModal = input(false);
  optionLabel = input<(option: FormControlOption) => string>(option => option.key);

  protected readonly selection = computed(() => this.value()
    .map(value => this.options().find(option => option.value == value) ?? (this.allowNew() ? toOption(value) : undefined))
    .filter(option => option !== undefined));

  protected readonly settings = computed(() => {
    const options = this.options();
    const search = (filter: string) => options.filter(o => String(o.value).toLowerCase().includes(filter.toLowerCase()));

    const settings = new TypeaheadSettings<FormControlOption>();
    settings.id = this.inputId();
    settings.multiple = true;
    settings.minCharacters = 0;
    settings.dropdownPosition = this.inModal() ? 'body' : 'relative';
    settings.fetchFn = filter => of(search(filter));
    settings.trackByIdentityFn = (_, option) => option.key;
    settings.selectionCompareFn = (a, b) => a.key === b.key;

    if (this.allowNew()) {
      settings.addIfNonExisting = true;
      settings.addTransformFn = toOption;
      settings.compareFnForAdd = (existing, filter) =>
        existing.filter(o => String(o.value).toLowerCase().includes(filter.toLowerCase()));
    }

    return settings;
  });

  protected select(options: FormControlOption[] | FormControlOption) {
    this.value.set((Array.isArray(options) ? options : [options]).map(option => option.value));
  }
}

function toOption(value: unknown): FormControlOption {
  return {key: String(value), value, default: false};
}
