import {Directive, effect, inject, input, inputBinding, Type, untracked, ViewContainerRef} from '@angular/core';
import {FieldTree, FormField} from '@angular/forms/signals';
import {FormControlDefinition, FormControlOption} from '@mnema/_models/generic-form/form';
import {FormComponent} from './form-component';

@Directive({
  selector: '[appFormComponentOutlet]',
})
export class FormComponentOutletDirective {

  private readonly viewContainer = inject(ViewContainerRef);

  component = input.required<Type<FormComponent<any>>>({alias: 'appFormComponentOutlet'});
  field = input.required<FieldTree<any>>();
  control = input.required<FormControlDefinition>();
  optionLabel = input.required<(option: FormControlOption) => string>();

  constructor() {
    effect(() => {
      const component = this.component();

      untracked(() => {
        this.viewContainer.clear();
        this.viewContainer.createComponent(component, {
          bindings: [
            inputBinding('control', this.control),
            inputBinding('optionLabel', this.optionLabel),
          ],
          directives: [{type: FormField, bindings: [inputBinding('formField', this.field)]}],
        });
      });
    });
  }
}
