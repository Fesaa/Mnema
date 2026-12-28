import {FormControlDefinition, FormType, ValueType} from '@mnema/_models/generic-form/form';

export const GENERIC_METADATA_FIELD = 'metadata';

export type FormModel = Record<string, any>;

type Raw = Record<string, any> | null | undefined;

const isMetadata = (control: FormControlDefinition) => control.field === GENERIC_METADATA_FIELD;

export function controlId(control: FormControlDefinition): string {
  return isMetadata(control) ? `${GENERIC_METADATA_FIELD}/${control.key}` : control.field;
}

export function valueControls(controls: FormControlDefinition[]): FormControlDefinition[] {
  return controls.flatMap(c => c.fieldType === FormType.FieldRow ? valueControls(c.controls ?? []) : [c]);
}

export function decode(controls: FormControlDefinition[], source: unknown): FormModel {
  const root = source as Raw;
  const model: FormModel = {};

  for (const control of valueControls(controls)) {
    const id = controlId(control);
    if (id in model) continue;

    const raw = isMetadata(control)
      ? metadataValue(root?.[GENERIC_METADATA_FIELD], control)
      : root?.[control.field] ?? control.defaultValue;

    model[id] = decodeValue(raw, control);
  }

  return model;
}

export function encode(controls: FormControlDefinition[], model: FormModel): Record<string, any> {
  const result: Record<string, any> = {};

  for (const control of valueControls(controls)) {
    const value = model[controlId(control)];
    const encoded = control.fieldType === FormType.Array
      ? (value as FormModel[]).map(row => encode(control.controls ?? [], row))
      : value;

    if (isMetadata(control)) {
      (result[GENERIC_METADATA_FIELD] ??= {})[control.key] = toMetadataStrings(encoded);
    } else {
      result[control.field] = encoded;
    }
  }

  return result;
}

function metadataValue(metadata: Raw, control: FormControlDefinition) {
  const values = metadata?.[control.key];
  if (!values || values.length === 0) return control.defaultValue;

  return control.fieldType === FormType.Array ? values.map(parseRow) : values;
}

function parseRow(row: unknown) {
  if (typeof row !== 'string') return row;

  try {
    return JSON.parse(row);
  } catch (e) {
    console.warn('Failed to parse metadata row, falling back to an empty one', row, e);
    return {};
  }
}

function toMetadataStrings(value: unknown): string[] {
  return (Array.isArray(value) ? value : [value])
    .filter(v => v !== null && v !== undefined)
    .map(v => typeof v === 'object' ? JSON.stringify(v) : String(v));
}

function decodeValue(raw: unknown, control: FormControlDefinition): unknown {
  switch (control.fieldType) {
    case FormType.Switch:
    case FormType.CheckBox:
      return toBoolean(raw);
    case FormType.Text:
    case FormType.DropDown:
      return toScalar(raw, control.valueType);
    case FormType.TextArea:
      return toText(raw);
    case FormType.Directory:
      // Stored paths start with a /, which reads like a filesystem root. Remove to avoid confusion. To bad for people on Linux with fully shared root
      return toText(raw).replace(/^\/+/, '');
    case FormType.MultiSelect:
    case FormType.MultiText:
    case FormType.CommaSeparatedValues:
      return isBlank(raw) ? [] : (Array.isArray(raw) ? raw : [raw]).map(v => toScalar(v, control.valueType));
    case FormType.Array:
      return Array.isArray(raw) ? raw.map(row => decode(control.controls ?? [], row)) : [];
    case FormType.FieldRow:
      throw new Error('Rows do not have a value');
  }
}

export function isBlank(value: unknown): boolean {
  return value === null || value === undefined || value === '' || Number.isNaN(value);
}

function toScalar(raw: unknown, valueType: ValueType) {
  switch (valueType) {
    case ValueType.Boolean:
      return toBoolean(raw);
    case ValueType.Integer:
      return toInteger(raw);
    case ValueType.String:
      return toText(raw);
  }
}

const toBoolean = (raw: unknown) => typeof raw === 'boolean' ? raw : String(raw).toLowerCase() === 'true';
const toText = (raw: unknown) => isBlank(raw) ? '' : String(raw);
const toInteger = (raw: unknown) => {
  const value = typeof raw === 'number' ? raw : parseInt(String(raw), 10);
  return Number.isNaN(value) ? null : value;
};
