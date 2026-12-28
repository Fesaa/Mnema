import {ChangeDetectionStrategy, Component, computed, input} from '@angular/core';
import {FieldTree, ValidationError} from '@angular/forms/signals';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgTemplateOutlet} from '@angular/common';
import {SafeHtmlPipe} from '@mnema/_pipes/safe-html-pipe';
import {WikiLinkComponent} from '@mnema/shared/_component/wiki-link/wiki-link.component';

type FieldError = { key: string; value: any };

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

  field = input.required<FieldTree<unknown>>();
  label = input<string>();
  help = input<string>();
  labelFor = input<string>();
  wikiLink = input<string>();
  /** Shows a dot next to the label */
  changed = input(false);
  layout = input<'stack' | 'inline'>('stack');

  protected readonly errors = computed(() => this.field()().errors().map(toFieldError));

  protected isArray(value: unknown): value is unknown[] {
    return Array.isArray(value);
  }
}

/** Our own validators have params, the ones from Angular are matched to the translations */
function toFieldError(error: ValidationError): FieldError {
  const {kind, params, ...rest} = error as ValidationError & Record<string, any>;

  switch (kind) {
    case 'minLength':
      return {key: 'minlength', value: {requiredLength: rest['minLength']}};
    case 'maxLength':
      return {key: 'maxlength', value: {requiredLength: rest['maxLength']}};
    case 'min':
      return {key: kind, value: {min: rest['min']}};
    case 'max':
      return {key: kind, value: {max: rest['max']}};
    default:
      return {key: kind, value: params ?? {}};
  }
}
