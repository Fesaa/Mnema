import {SchemaPath, validate} from '@angular/forms/signals';

export function startsWith(path: SchemaPath<any>, prefix: string) {
  validate(path, ({value}) => {
    const current = value();
    if (typeof current !== 'string' || current.startsWith(prefix)) return undefined;

    return {kind: 'startsWith', params: {prefix}};
  });
}

export function isUrl(path: SchemaPath<any>) {
  validate(path, ({value}) => {
    const current = value();
    if (typeof current !== 'string' || URL.canParse(current)) return undefined;

    return {kind: 'isUrl'};
  });
}

export function wholeNumber(path: SchemaPath<any>) {
  validate(path, ({value}) => {
    const current = value();
    if (current === null || Number.isInteger(current)) return undefined;

    return {kind: 'wholeNumber'};
  });
}
