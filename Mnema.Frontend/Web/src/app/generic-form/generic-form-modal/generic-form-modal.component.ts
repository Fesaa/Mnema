import {ChangeDetectionStrategy, Component, computed, inject, model, TemplateRef} from '@angular/core';
import {TranslocoDirective} from "@jsverse/transloco";
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {GenericFormComponent} from "../generic-form.component";
import {FormDefinition} from "@mnema/_models/generic-form/form";
import {createGenericForm} from "../generic-form";
import {NgTemplateOutlet} from "@angular/common";
import {SaveBarComponent, ValidationConfiguration} from "@mnema/shared/form/save-bar/save-bar.component";
import {MetadataBag} from "@mnema/_models/downloads/search";

@Component({
  selector: 'app-generic-form-modal',
  imports: [
    TranslocoDirective,
    GenericFormComponent,
    NgTemplateOutlet,
    SaveBarComponent,
  ],
  templateUrl: './generic-form-modal.component.html',
  styleUrl: './generic-form-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GenericFormModalComponent<T extends object> {

  private readonly modal = inject(NgbActiveModal);

  translationKey = model.required<string>();
  formDefinition = model.required<FormDefinition>();
  initialValue = model.required<T>();
  double = model<boolean>(true);
  title = model<string>();
  showChanges = model(false);
  descriptionTemplate = model<TemplateRef<any>>();
  validationConfiguration = model<ValidationConfiguration>({enabled: false, endpoint:' '});

  protected readonly form = createGenericForm({
    controls: () => this.formDefinition().controls,
    source: () => this.initialValue(),
  });

  protected readonly metadata = computed(() => (this.form.value() as {metadata?: MetadataBag}).metadata);

  close() {
    this.modal.dismiss();
  }

  save() {
    this.modal.close({
      ...this.initialValue(),
      ...this.form.value()
    });
  }
}
