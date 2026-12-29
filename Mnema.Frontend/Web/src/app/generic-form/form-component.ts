import {InjectionToken, InputSignal, Type} from '@angular/core';
import {FormValueControl} from '@angular/forms/signals';
import {FormControlDefinition, FormControlOption} from '@mnema/_models/generic-form/form';

export interface FormComponent<T> extends FormValueControl<T> {
  control: InputSignal<FormControlDefinition>;
  optionLabel: InputSignal<(option: FormControlOption) => string>;
}

export type FormComponentRegistration = {
  key: string;
  component: Type<FormComponent<any>>;
}

export const FORM_COMPONENTS = new InjectionToken<FormComponentRegistration[]>('FORM_COMPONENTS');
