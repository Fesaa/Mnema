
export type FormDefinition = {
  key: string;
  descriptionKey: string;
  controls: FormControlDefinition[];
}
export type FormControlDefinition = {
  key: string;
  /** Defaults to the key of the form */
  translationPrefix?: string;
  field: string;
  validators: { [key: string]: string[] };
  advanced: boolean;
  forceSingle: boolean;

  fieldType: FormType;
  valueType: ValueType;
  disabled: boolean;
  inline: boolean;
  hideText: boolean;
  wikiLink?: string;
  hidden: boolean;
  groupKey?: string;
  component?: string;

  defaultValue: any;
  options?: FormControlOption[];
  controls?: FormControlDefinition[];
}
export type FormControlOption = {
  key: string;
  translationPrefix?: string;
  /** key is the text to show as is, not a translation key */
  literal?: boolean;
  value: any;
  default: boolean;
}

export enum FormType {
  Switch = 0,
  DropDown = 1,
  MultiSelect = 2,
  Text = 3,
  Directory = 4,
  MultiText = 5,
  Array = 6,
  CommaSeparatedValues = 7,
  CheckBox = 8,
  FieldRow = 9,
  TextArea = 10,
}

export enum ValueType {
  Boolean = 1,
  Integer = 2,
  String = 3,
}

export type GenericBag = { [key: string]: any[] };
