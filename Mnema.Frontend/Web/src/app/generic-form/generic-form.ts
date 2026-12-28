import {computed, inject, Injector, linkedSignal, Signal, untracked} from '@angular/core';
import {FieldTree, form} from '@angular/forms/signals';
import {FormControlDefinition} from '@mnema/_models/generic-form/form';
import {deepEqual, FormEdits, trackEdits} from '@mnema/shared/form/form-edits';
import {decode, encode, FormModel} from './form-codec';
import {applyRules} from './form-rules';

export interface GenericFormOptions<T extends object> {
  controls: () => FormControlDefinition[] | undefined;
  source: () => T | null | undefined;
}

export interface GenericForm<T extends object> extends FormEdits {
  tree: Signal<FieldTree<FormModel>>;
  saved: Signal<FormModel>;
  value: Signal<T>;
  load(source: T): void;
  reset(): void;
  markSaved(): void;
}

/**
 * Has to be called in an injection context.
 */
export function createGenericForm<T extends object>(options: GenericFormOptions<T>): GenericForm<T> {
  const injector = inject(Injector);

  const controls = computed(() => options.controls() ?? []);
  const saved = linkedSignal(() => decode(controls(), options.source()), {equal: deepEqual});
  const model = linkedSignal(() => saved());

  const tree = computed(() => {
    const current = controls();
    return untracked(() => form(model, path => applyRules(path, current), {injector}));
  });

  return {
    ...trackEdits(tree, saved),
    tree,
    saved: saved.asReadonly(),
    // The controls come from the server, that they match T can't be checked
    value: computed(() => encode(controls(), model()) as T),
    load: source => model.set(decode(controls(), source)),
    reset: () => model.set(saved()),
    markSaved: () => saved.set(model()),
  };
}
