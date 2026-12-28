import {ChangeDetectionStrategy, ChangeDetectorRef, Component, computed, inject, input, output, untracked} from '@angular/core';

import {FormControlDefinition, FormControlOption, FormDefinition, FormType} from "@mnema/_models/generic-form/form";
import {
  FormArray,
  FormBuilder,
  FormControl,
  FormGroup,
  NonNullableFormBuilder,
  ReactiveFormsModule
} from "@angular/forms";
import {GENERIC_METADATA_FIELD, GenericFormFactoryService} from "./generic-form-factory.service";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {TypeaheadComponent} from "../type-ahead/typeahead.component";
import {ModalService} from "../_services/modal.service";
import {filter, tap} from "rxjs";
import {FormFieldComponent} from "@mnema/shared/form/form-field/form-field.component";
import {PillInputComponent} from "@mnema/shared/form/pill-input/pill-input.component";
import {UtilityService} from "@mnema/_services/utility.service";
import {WikiLinkComponent} from "@mnema/shared/_component/wiki-link/wiki-link.component";
import {NgTemplateOutlet} from "@angular/common";
import {Breakpoint} from "@mnema/_models/common/breakpoint";

@Component({
  selector: 'app-generic-form',
  imports: [
    ReactiveFormsModule,
    TranslocoDirective,
    TypeaheadComponent,
    FormFieldComponent,
    PillInputComponent,
    WikiLinkComponent,
    NgTemplateOutlet,
  ],
  templateUrl: './generic-form.component.html',
  styleUrl: './generic-form.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GenericFormComponent<T> {

  private readonly nonNullableFormGroupBuilder = inject(NonNullableFormBuilder);
  private readonly nullableFormGroupBuilder = inject(FormBuilder);
  protected readonly genericFormFactoryService = inject(GenericFormFactoryService);
  private readonly modalService = inject(ModalService);
  private readonly cdr = inject(ChangeDetectorRef);
  protected readonly utilityService = inject(UtilityService);

  formDefinition = input.required<FormDefinition>();
  initialValue = input.required<T>();
  nullable = input(false);
  double = input<boolean>(true);
  inline = input<boolean>(false);
  inModal = input<boolean>(false);
  showChanges = input(false);
  supplyFormGroup = input<FormGroup>();

  formGroupTracker = output<FormGroup>();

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

  /** Switches sharing a row with another kind of field, only these have a label to line up with */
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

  protected formGroupBuilder = computed(() =>
    this.nullable() ? this.nullableFormGroupBuilder : this.nonNullableFormGroupBuilder);

  genericForm = computed(() => {

    const fb = this.formGroupBuilder();

    const formGroup = this.genericFormFactoryService.createFormGroup(
      untracked(this.initialValue),
      this.formDefinition().controls,
      fb,
      this.supplyFormGroup()
    );

    this.formGroupTracker.emit(formGroup);

    return formGroup;
  });

  protected getFormControl(control: FormControlDefinition): FormControl {
    if (control.field === GENERIC_METADATA_FIELD) {
      return this.genericForm().get(GENERIC_METADATA_FIELD)?.get(control.key) as FormControl;
    }

    return this.genericForm().get(control.field) as FormControl;
  }

  protected getFormArray(control: FormControlDefinition): FormArray<FormGroup> {
    if (control.field === GENERIC_METADATA_FIELD) {
      return this.genericForm().get(GENERIC_METADATA_FIELD)?.get(control.key) as FormArray<FormGroup>;
    }

    return this.genericForm().get(control.field) as FormArray<FormGroup>;
  }

  protected addArrayItem(control: FormControlDefinition): void {
    const array = this.getFormArray(control);
    array.push(
      this.genericFormFactoryService.createArrayItem(
        control,
        this.formGroupBuilder()
      )
    );
    array.markAsDirty();
  }

  protected removeArrayItem(control: FormControlDefinition, index: number) {
    const array = this.getFormArray(control);
    array.removeAt(index);
    array.markAsDirty();
  }

  protected getFormGroup(control: FormControlDefinition) {
    if (control.field === GENERIC_METADATA_FIELD) {
      return this.genericForm().get(GENERIC_METADATA_FIELD) as FormGroup;
    }

    return this.genericForm();
  }

  protected getFormControlName(control: FormControlDefinition) {
    if (control.field === GENERIC_METADATA_FIELD) {
      return control.key;
    }

    return control.field;
  }

  protected getFormOption(control: FormControlDefinition, value: any) {
    return control.options?.find(option => option.value === value);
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

  protected patchTypeAheadControlValue($event: FormControlOption[] | FormControlOption, formControl: FormControl) {
    const options = Array.isArray($event) ? $event : [$event];
    const formValue = options.map(option => option.value);

    formControl.setValue(formValue);
    formControl.markAsDirty();
  }

  protected patchPills(values: string[], formControl: FormControl) {
    formControl.setValue(values);
    formControl.markAsDirty();
  }

  protected readonly FormType = FormType;

  protected pickDirectory(formControl: FormControl) {
    this.modalService.getDirectory$('', {copy: true, filter: true, create: true, showFiles: false}).pipe(
      filter(directory => !!directory),
      tap(directory => {
        formControl.setValue(directory);
        formControl.markAsDirty();
        this.cdr.markForCheck();
      }),
    ).subscribe();
  }

  protected readonly Breakpoint = Breakpoint;

  private readonly collapseThreshold = 5;
  private collapsedArrays = new Set<string>();
  private hasRunInitialCollapse = new Set<string>();

  isArrayCollapsed(control: FormControlDefinition): boolean {
    if (!this.hasRunInitialCollapse.has(control.key)) {
      this.hasRunInitialCollapse.add(control.key);

      if (this.getFormArray(control).length > this.collapseThreshold) {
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
