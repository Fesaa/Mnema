import {computed, Signal} from '@angular/core';
import {FieldTree} from '@angular/forms/signals';

export interface FormEdits {
  changes: Signal<number>;
  errors: Signal<number>;
}

export interface TrackedEdits<T> extends FormEdits {
  isChanged(key: keyof T): boolean;
}

export function trackEdits<T extends object>(tree: () => FieldTree<T>, saved: () => T): TrackedEdits<T> {
  const changed = computed(() => {
    const value = tree()().value() as T;
    const savedValue = saved();

    return new Set((Object.keys(value) as (keyof T)[]).filter(key => !deepEqual(value[key], savedValue[key])));
  });

  return {
    changes: computed(() => changed().size),
    errors: computed(() => new Set(tree()().errorSummary().map(error => error.fieldTree)).size),
    isChanged: key => changed().has(key),
  };
}

export function deepEqual(a: unknown, b: unknown): boolean {
  if (Object.is(a, b)) return true;
  if (typeof a !== 'object' || typeof b !== 'object' || a === null || b === null) return false;
  if (Array.isArray(a) !== Array.isArray(b)) return false;

  const aKeys = Object.keys(a);
  if (aKeys.length !== Object.keys(b).length) return false;

  return aKeys.every(key => Object.hasOwn(b, key)
    && deepEqual((a as Record<string, unknown>)[key], (b as Record<string, unknown>)[key]));
}
