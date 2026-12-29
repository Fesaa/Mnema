import {ChangeDetectionStrategy, Component, computed, inject, input} from '@angular/core';

import {FormControlDefinition, FormControlOption, FormDefinition, FormType, ValueType} from "@mnema/_models/generic-form/form";
import {FieldTree, FormField} from "@angular/forms/signals";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {ModalService} from "../_services/modal.service";
import {filter, tap} from "rxjs";
import {FormFieldComponent} from "@mnema/shared/form/form-field/form-field.component";
import {deepEqual} from "@mnema/shared/form/form-edits";
import {EnumOption, SettingSelectComponent} from "@mnema/shared/form/setting-enum-select/setting-select.component";
import {PillInputComponent} from "@mnema/shared/form/pill-input/pill-input.component";
import {UtilityService} from "@mnema/_services/utility.service";
import {WikiLinkComponent} from "@mnema/shared/_component/wiki-link/wiki-link.component";
import {NgTemplateOutlet} from "@angular/common";
import {Breakpoint} from "@mnema/_models/common/breakpoint";
import {controlId, decode, FormModel} from "./form-codec";
import {OptionTypeaheadComponent} from "./option-typeahead/option-typeahead.component";
import {FORM_COMPONENTS} from "./form-component";
import {FormComponentOutletDirective} from "./form-component-outlet.directive";

@Component({
  selector: 'app-generic-form',
  imports: [
    FormField,
    TranslocoDirective,
    OptionTypeaheadComponent,
    SettingSelectComponent,
    FormFieldComponent,
    PillInputComponent,
    WikiLinkComponent,
    NgTemplateOutlet,
    FormComponentOutletDirective,
  ],
  templateUrl: './generic-form.component.html',
  styleUrl: './generic-form.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GenericFormComponent {

  private readonly modalService = inject(ModalService);
  protected readonly utilityService = inject(UtilityService);
  private readonly customComponents = inject(FORM_COMPONENTS, {optional: true}) ?? [];

  formDefinition = input.required<FormDefinition>();
  fields = input.required<FieldTree<FormModel>>();
  saved = input<FormModel>();
  double = input<boolean>(true);
  inline = input<boolean>(false);
  inModal = input<boolean>(false);

  protected toShowControl = computed(() => this.formDefinition().controls.filter(c => !c.hidden));

  protected groupedControls = computed(() => {
    const groups: { key: string | null; controls: FormControlDefinition[] }[] = [];

    for (const control of this.toShowControl()) {
      const key = control.groupKey ?? null;
      const current = groups[groups.length - 1];

      if (current && current.key === key) {
        current.controls.push(control);
      } else {
        groups.push({key, controls: [control]});
      }
    }

    return groups;
  });

  protected switchesBesideField = computed(() => {
    const isSwitch = (control: FormControlDefinition) => control.fieldType === FormType.Switch;

    return new Set(this.groupedControls()
      .flatMap(group => this.toRows(group.controls))
      .filter(row => !row.every(isSwitch))
      .flatMap(row => row.filter(isSwitch)));
  });

  private toRows(controls: FormControlDefinition[]) {
    if (this.inline()) return [controls];

    const rows: FormControlDefinition[][] = [];
    let open: FormControlDefinition[] | null = null;

    for (const control of controls) {
      if (!this.isHalfWidth(control)) {
        rows.push([control]);
        open = null;
      } else if (open) {
        open.push(control);
        open = null;
      } else {
        open = [control];
        rows.push(open);
      }
    }

    return rows;
  }

  protected isHalfWidth(control: FormControlDefinition) {
    return this.double() && !control.forceSingle
      && control.fieldType !== FormType.Array && control.fieldType !== FormType.TextArea;
  }

  protected customComponent(control: FormControlDefinition) {
    if (!control.component) return undefined;

    return this.customComponents.find(c => c.key === control.component)?.component;
  }

  protected getField(control: FormControlDefinition): any {
    return (this.fields() as Record<string, any>)[controlId(control)];
  }

  private getRows(control: FormControlDefinition): FieldTree<FormModel[]> {
    return this.getField(control);
  }

  protected isChanged(control: FormControlDefinition): boolean {
    const saved = this.saved();
    return saved !== undefined && !deepEqual(this.getField(control)().value(), saved[controlId(control)]);
  }

  protected savedRow(control: FormControlDefinition, index: number): FormModel | undefined {
    const rows: FormModel[] | undefined = this.saved()?.[controlId(control)];
    const row = this.getRows(control)().value()[index];

    return rows?.find(savedRow => deepEqual(savedRow, row)) ?? rows?.[index];
  }

  protected addArrayItem(control: FormControlDefinition): void {
    this.getRows(control)().value.update(rows => [...rows, decode(control.controls ?? [], {})]);
  }

  protected removeArrayItem(control: FormControlDefinition, index: number) {
    this.getRows(control)().value.update(rows => rows.filter((_, i) => i !== index));
  }

  protected selectOptions(control: FormControlDefinition, translationPrefix: string): EnumOption<unknown>[] {
    return (control.options ?? []).map(option => ({
      value: option.value,
      label: this.getFormOptionsTranslation(control, option, translationPrefix),
    }));
  }

  protected optionLabel(control: FormControlDefinition, translationPrefix: string) {
    return (option: FormControlOption) => this.getFormOptionsTranslation(control, option, translationPrefix);
  }

  getFormOptionsTranslation(control: FormControlDefinition, option: FormControlOption, translationPrefix: string) {
    if (option.literal) {
      return option.key;
    }

    if (option.translationPrefix) {
      return translate(`${option.translationPrefix}.${option.key}`);
    }

    return translate(`${translationPrefix}.${control.key}.${option.key}`);
  }

  protected pickDirectory(control: FormControlDefinition) {
    this.modalService.getDirectory$('', {copy: true, filter: true, create: true, showFiles: false}).pipe(
      filter(directory => !!directory),
      tap(directory => this.getField(control)().value.set(directory)),
    ).subscribe();
  }

  protected readonly FormType = FormType;
  protected readonly ValueType = ValueType;
  protected readonly Breakpoint = Breakpoint;

  private readonly collapseThreshold = 5;
  private collapsedArrays = new Set<string>();
  private hasRunInitialCollapse = new Set<string>();

  isArrayCollapsed(control: FormControlDefinition): boolean {
    if (!this.hasRunInitialCollapse.has(control.key)) {
      this.hasRunInitialCollapse.add(control.key);

      if (this.getRows(control)().value().length > this.collapseThreshold) {
        this.collapsedArrays.add(control.key);
      }
    }

    return this.collapsedArrays.has(control.key);
  }

  toggleArrayCollapsed(control: FormControlDefinition): void {
    this.collapsedArrays.has(control.key)
      ? this.collapsedArrays.delete(control.key)
      : this.collapsedArrays.add(control.key);
  }

  getFieldRowColClass(control: FormControlDefinition): string {
    if (!control.controls)
      throw new Error('getFieldRowColClass called on a control with controls');

    return {
      1: 'col-12',
      2: 'col-6',
      3: 'col-4',
      4: 'col-3',
    }[control.controls.length] ?? 'col';
  }

}
