import {ChangeDetectionStrategy, Component, computed, EventEmitter, inject, signal} from '@angular/core';
import {CdkDragDrop, moveItemInArray} from '@angular/cdk/drag-drop';
import {finalize, forkJoin, switchMap} from 'rxjs';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {ItemListComponent} from '@mnema/shared/_component/item-list/item-list.component';
import {PageLoader} from '@mnema/shared/_component/paginator/paginator.component';
import {BadgeComponent} from '@mnema/shared/_component/badge/badge.component';
import {GenericFormModalComponent} from '@mnema/generic-form/generic-form-modal/generic-form-modal.component';
import {DefaultModalOptions} from '@mnema/_models/default-modal-options';
import {ModalService} from '@mnema/_services/modal.service';
import {ProviderNamePipe} from '@mnema/_pipes/provider-name.pipe';
import {ReleaseFilterService} from './release-filter.service';
import {
  describeRule,
  ReleaseFilterAction,
  ReleaseFilterField,
  ReleaseFilterOperator,
  ReleaseFilterRule
} from '@mnema/_models/release-filter';

@Component({
  selector: 'app-release-filters-settings',
  imports: [
    TranslocoDirective,
    ItemListComponent,
    ProviderNamePipe,
    BadgeComponent,
  ],
  templateUrl: './release-filters-settings.component.html',
  styleUrl: './release-filters-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseFiltersSettingsComponent {

  private readonly releaseFilterService = inject(ReleaseFilterService);
  private readonly modalService = inject(ModalService);

  protected readonly describeRule = describeRule;

  protected pageReloader = new EventEmitter<void>();
  protected currentItems = signal<ReleaseFilterRule[]>([]);
  protected pageLoader = computed<PageLoader<ReleaseFilterRule>>(() => {
    return (pageNumber: number, pageSize: number) => this.releaseFilterService.all(pageNumber, pageSize);
  });

  protected trackBy(_: number, rule: ReleaseFilterRule) {
    return rule.id;
  }

  edit(rule: ReleaseFilterRule | null) {
    this.releaseFilterService.form().pipe(
      switchMap(form => {
        const [modal, component] = this.modalService.open(GenericFormModalComponent, DefaultModalOptions);

        component.double.set(true);
        component.formDefinition.set(form);
        component.initialValue.set(rule ?? this.emptyRule());
        component.translationKey.set('settings.release-filters.edit');

        return this.modalService.onClose$<ReleaseFilterRule>(modal);
      }),
      switchMap(rule => rule.id
        ? this.releaseFilterService.update(rule.id, rule)
        : this.releaseFilterService.create(rule)),
      finalize(() => this.pageReloader.emit()),
    ).subscribe();
  }

  remove(rule: ReleaseFilterRule) {
    this.modalService.confirm$(
      {question: translate('settings.release-filters.confirm-delete', {name: rule.name})}, true)
      .pipe(
        switchMap(() => this.releaseFilterService.delete(rule.id)),
        finalize(() => this.pageReloader.emit()),
      ).subscribe();
  }

  toggleEnabled(rule: ReleaseFilterRule) {
    this.releaseFilterService.patch(rule.id, {enabled: !rule.enabled})
      .pipe(finalize(() => this.pageReloader.emit()))
      .subscribe();
  }

  onDrop(event: CdkDragDrop<ReleaseFilterRule[]>) {
    if (event.previousIndex === event.currentIndex) return;

    // Mutate the bound array so the list stays put; persist the new orders without
    // triggering a reload (reloading mid-drop makes the rows disappear)
    const items = event.container.data;
    moveItemInArray(items, event.previousIndex, event.currentIndex);

    const changed = items
      .map((rule, index) => ({rule, newOrder: index}))
      .filter(x => x.rule.order !== x.newOrder);

    items.forEach((rule, index) => rule.order = index);

    if (changed.length === 0) return;

    forkJoin(changed.map(c => this.releaseFilterService.patch(c.rule.id, {order: c.newOrder})))
      .subscribe();
  }

  private emptyRule(): ReleaseFilterRule {
    return {
      id: '',
      name: '',
      field: ReleaseFilterField.Title,
      operator: ReleaseFilterOperator.Contains,
      value: '',
      action: ReleaseFilterAction.Reject,
      score: 0,
      order: this.currentItems().reduce((max, r) => Math.max(max, r.order), -1) + 1,
      enabled: true,
      provider: null,
      createdUtc: '',
      lastModifiedUtc: '',
    };
  }
}
