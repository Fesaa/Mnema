import {untracked} from '@angular/core';
import {
  applyEach,
  FieldContext,
  max,
  maxLength,
  min,
  minLength,
  pattern,
  SchemaPath,
  SchemaPathTree,
  validate,
  validateHttp
} from '@angular/forms/signals';
import {environment} from '@env/environment';
import {FormControlDefinition, FormType, ValueType} from '@mnema/_models/generic-form/form';
import {controlId, FormModel, isBlank, valueControls} from './form-codec';
import {isUrl, startsWith, wholeNumber} from '@mnema/shared/validators';

type Path = SchemaPath<any>;
type Siblings = (ctx: FieldContext<any>) => unknown;
type Rule = (path: Path, argument: any, siblings: Siblings) => void;

const Rules: Record<string, Rule> = {
  required: path => validate(path, ({value}) => isBlank(value()) ? {kind: 'required'} : undefined),
  notEmpty: path => validate(path, ({value}) => value()?.length ? undefined : {kind: 'notEmpty'}),
  minLength: (path, length) => minLength(path, Number(length)),
  maxLength: (path, length) => maxLength(path, Number(length)),
  min: (path, minimum) => min(path, Number(minimum)),
  max: (path, maximum) => max(path, Number(maximum)),
  pattern: (path, source) => pattern(path, wholeValue(source)),
  startsWith: (path, prefix) => startsWith(path, prefix),
  isUrl: path => isUrl(path),
  serverSideValidation: (path, url, siblings) => validateHttp<any, Record<string, unknown> | null>(path, {
    request: ctx => ({
      url: environment.apiUrl + url,
      method: 'POST',
      body: {formValue: ctx.value(), siblingValues: siblings(ctx)},
    }),
    debounce: 200,
    onSuccess: errors => Object.entries(errors ?? {}).map(([kind, params]) => ({kind, params})),
    // Don't block saving when the check itself fails
    onError: () => undefined,
  }),
};

export function applyRules(path: SchemaPathTree<FormModel>, controls: FormControlDefinition[]) {
  applyControls(path, controls, ctx => untracked(() => ctx.valueOf(path)));
}

function applyControls(path: SchemaPathTree<FormModel>, controls: FormControlDefinition[], siblings: Siblings) {
  const seen = new Set<string>();

  for (const control of valueControls(controls)) {
    const id = controlId(control);
    if (seen.has(id)) continue;
    seen.add(id);

    const field = (path as Record<string, any>)[id] as Path;

    if (control.fieldType === FormType.Array) {
      applyEach(field as SchemaPath<FormModel[]>, item => {
        const row = item as unknown as SchemaPathTree<FormModel>;
        applyControls(row, control.controls ?? [], ctx => ctx.valueOf(row));
      });
    }

    if (control.fieldType === FormType.Text && control.valueType === ValueType.Integer) {
      wholeNumber(field);
    }

    for (const [key, args] of Object.entries(control.validators ?? {})) {
      const rule = Rules[key];
      if (rule) {
        rule(field, args?.[0], siblings);
      } else {
        console.warn(`No validator found matching key '${key}'`);
      }
    }
  }
}

function wholeValue(source: string): RegExp {
  return new RegExp((source.startsWith('^') ? '' : '^') + source + (source.endsWith('$') ? '' : '$'));
}
