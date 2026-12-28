import {ChangeDetectionStrategy, Component, computed, contentChild, input, model, output, TemplateRef} from '@angular/core';
import {FormValueControl} from "@angular/forms/signals";
import {NgTemplateOutlet} from "@angular/common";

export interface EnumOption<T> {
  value: T;
  label?: string;
  title?: string;
}

export const EnumAll = -1;
export type EnumAllType = typeof EnumAll;

/**
 * A wrapper around a native select element, which can only hold strings. Options are matched by their position,
 * the value keeps its type whatever it is.
 *
 * Copied and modified from Kavita
 */
@Component({
  imports: [
    NgTemplateOutlet,
  ],
  selector: 'app-setting-select',
  styleUrl: './setting-select.component.scss',
  templateUrl: './setting-select.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SettingSelectComponent<T> implements FormValueControl<T | null> {

  inputId = input<string | undefined>(undefined);
  ariaLabel = input<string | null>(null);
  /**
   * Id of the element describing this select
   */
  ariaDescribedBy = input<string | undefined>(undefined);
  value = model<T | null>(null);
  disabled = input(false);
  touch = output<void>();
  extraClasses = input<string>('');
  /** When set, renders a leading empty option that selects `null` */
  placeholder = input<string | undefined>(undefined);

  options = input.required<readonly (EnumOption<T> | T)[]>();
  template = contentChild<TemplateRef<never>>('template');

  protected readonly items = computed(() => this.options().map(option => this.toOption(option)));
  protected readonly selectedIndex = computed(() => this.items().findIndex(item => item.value === this.value()));

  protected onSelectionChange(event: Event) {
    const index = (event.target as HTMLSelectElement).value;
    this.value.set(index === '' ? null : this.items()[Number(index)].value);
  }

  private toOption(option: EnumOption<T> | T): { value: T, label: string } {
    if (typeof option === 'object' && option !== null && 'value' in option) {
      return {value: option.value, label: option.title ?? option.label ?? String(option.value)};
    }

    return {value: option as T, label: String(option)};
  }
}
