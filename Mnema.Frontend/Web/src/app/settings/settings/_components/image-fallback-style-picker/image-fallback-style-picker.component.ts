import {ChangeDetectionStrategy, Component, computed, input, model, output} from '@angular/core';
import {translate} from '@jsverse/transloco';
import {FormComponent} from '@mnema/generic-form/form-component';
import {FormControlDefinition, FormControlOption} from '@mnema/_models/generic-form/form';
import {ImageFallbackStyle} from '@mnema/_models/settings/preferences';
import {ImageComponent} from '@mnema/shared/_component/image/image.component';

@Component({
  selector: 'app-image-fallback-style-picker',
  imports: [ImageComponent],
  templateUrl: './image-fallback-style-picker.component.html',
  styleUrl: './image-fallback-style-picker.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImageFallbackStylePickerComponent implements FormComponent<ImageFallbackStyle[]> {

  value = model<ImageFallbackStyle[]>([]);
  touch = output<void>();
  disabled = input(false);
  control = input.required<FormControlDefinition>();
  optionLabel = input.required<(option: FormControlOption) => string>();

  protected readonly styles = computed(() => (this.control().options ?? []).map(option => ({
    value: option.value as ImageFallbackStyle,
    label: this.optionLabel()(option),
    selected: this.value().includes(option.value),
    preview: this.previewUrl(option.value),
  })));

  protected toggle(style: ImageFallbackStyle) {
    // Keeps the order of the options, so selecting a style again isn't seen as a change
    this.value.set(this.styles()
      .filter(s => s.value === style ? !s.selected : s.selected)
      .map(s => s.value));
    this.touch.emit();
  }

  private previewUrl(style: ImageFallbackStyle) {
    const title = translate('settings.preferences.imageFallbackStyles-preview');

    return `proxy/fallback?title=${encodeURIComponent(title)}&style=${style}`;
  }
}
