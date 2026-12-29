import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  EventEmitter,
  inject,
  signal
} from '@angular/core';
import {ModalService} from "../../../../../../_services/modal.service";
import {PageLoader} from "../../../../../../shared/_component/paginator/paginator.component";
import {finalize, map, of, switchMap} from "rxjs";
import {GenericFormModalComponent} from "../../../../../../generic-form/generic-form-modal/generic-form-modal.component";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {IntegrationService} from "./integration.service";
import {IntegrationTypePipe} from "./_pipes/integration-type.pipe";
import {NgbDropdownModule, NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {ItemListComponent} from "@mnema/shared/_component/item-list/item-list.component";
import {takeUntilDestroyed} from "@angular/core/rxjs-interop";
import {IntegrationIconComponent} from "@mnema/shared/_component/integration-icon/integration-icon.component";
import {Integration, IntegrationType} from "@mnema/_models/integrations/integration";
import {FormService} from "@mnema/_services/form.service";

@Component({
  selector: 'app-integration-settings',
  imports: [
    IntegrationTypePipe,
    TranslocoDirective,
    NgbDropdownModule,
    NgbTooltip,
    ItemListComponent,
    IntegrationIconComponent,
  ],
  templateUrl: './integration-settings.component.html',
  styleUrl: './integration-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class IntegrationSettingsComponent {

  private readonly integrationService = inject(IntegrationService);
  private readonly formService = inject(FormService);
  private readonly modalService = inject(ModalService);
  private readonly destroyRef = inject(DestroyRef);

  protected pageReloader = new EventEmitter<void>();
  protected freeTypes = signal<IntegrationType[]>([]);

  pageLoader = computed<PageLoader<Integration>>(() => {
    return (pageNumber: number, pageSize: number) => {
      return this.integrationService.getIntegrations(pageNumber, pageSize);
    };
  });

  constructor() {
    this.refreshFreeTypes();
  }

  trackBy(_: number, client: Integration) {
    return client.id;
  }

  edit(client: Integration | null, type?: IntegrationType) {
    if (client == null && type == null) return;

    const type$ = client == null ? of(type!) : of(client.type);

    type$.pipe(
      switchMap(type => this.formService.getIntegrationForm(type).pipe(
        map(form => ({form, type}))
      )),
      switchMap(({form, type}) => {
        const [modal, component] = this.modalService.open(GenericFormModalComponent, DefaultModalOptions);

        component.double.set(true);
        component.formDefinition.set(form);
        component.initialValue.set(client ?? {type: type, metadata: {}});
        component.translationKey.set('settings.integration.edit');
        component.validationConfiguration.set({
          enabled: true,
          endpoint: `Integration/validate?integrationType=${type}`
        });

        return this.modalService.onClose$<Integration>(modal);
      }),
      switchMap(c => this.integrationService.updateIntegration(c)),
      finalize(() => {
        this.refreshFreeTypes();
        this.pageReloader.emit();
      }),
    ).subscribe()
  }

  releaseLock(client: Integration) {
    this.modalService.confirm$({question: translate('settings.integration.release-lock.title'),
    }, true)
      .pipe(
        switchMap(() => this.integrationService.releaseLock(client.id)),
        finalize(() => this.pageReloader.emit()),
      ).subscribe();
  }

  remove(client: Integration) {
    this.modalService.confirm$({question: translate('settings.integration.delete.title'),
    }, true)
      .pipe(
        switchMap(() => this.integrationService.deleteIntegration(client.id)),
        finalize(() => {
          this.refreshFreeTypes();
          this.pageReloader.emit();
        }),
      ).subscribe();
  }

  private refreshFreeTypes() {
    this.integrationService.getFreeTypes().pipe(
      takeUntilDestroyed(this.destroyRef),
    ).subscribe(types => this.freeTypes.set(types));
  }

  protected readonly IntegrationType = IntegrationType;
}
