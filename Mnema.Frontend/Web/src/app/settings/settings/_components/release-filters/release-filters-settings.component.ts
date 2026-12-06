import {ChangeDetectionStrategy, Component, DestroyRef, inject, OnInit, signal} from '@angular/core';
import {takeUntilDestroyed, toSignal} from '@angular/core/rxjs-interop';
import {CdkDrag, CdkDragDrop, CdkDragHandle, CdkDropList, moveItemInArray} from '@angular/cdk/drag-drop';
import {forkJoin, switchMap} from 'rxjs';
import {translate, TranslocoDirective} from '@jsverse/transloco';
import {BadgeComponent} from '@mnema/shared/_component/badge/badge.component';
import {ModalService} from '@mnema/_services/modal.service';
import {ProviderNamePipe} from '@mnema/_pipes/provider-name.pipe';
import {ReleaseFilterActionPipe} from '@mnema/_pipes/release-filter-action.pipe';
import {ReleaseFilterRuleSummaryPipe} from '@mnema/_pipes/release-filter-rule-summary.pipe';
import {ReleaseFilterService} from './release-filter.service';
import {
  ReleaseFilterAction,
  ReleaseFilterField,
  ReleaseFilterOperator,
  ReleaseFilterRule
} from '@mnema/_models/release-filter';
import {
  ReleaseFilterRuleEditorComponent
} from './release-filter-rule-editor/release-filter-rule-editor.component';

@Component({
  selector: 'app-release-filters-settings',
  imports: [
    TranslocoDirective,
    CdkDropList,
    CdkDrag,
    CdkDragHandle,
    BadgeComponent,
    ProviderNamePipe,
    ReleaseFilterActionPipe,
    ReleaseFilterRuleSummaryPipe,
    ReleaseFilterRuleEditorComponent,
  ],
  templateUrl: './release-filters-settings.component.html',
  styleUrl: './release-filters-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseFiltersSettingsComponent implements OnInit {

  private readonly releaseFilterService = inject(ReleaseFilterService);
  private readonly modalService = inject(ModalService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly ReleaseFilterAction = ReleaseFilterAction;
  protected readonly fields = toSignal(this.releaseFilterService.fields(), {initialValue: []});

  protected rules = signal<ReleaseFilterRule[]>([]);
  protected loaded = signal(false);
  protected expandedId = signal<string | null>(null);
  protected draftRule = signal<ReleaseFilterRule | null>(null);

  ngOnInit() {
    this.load();
  }

  protected toggle(rule: ReleaseFilterRule) {
    this.draftRule.set(null);
    this.expandedId.update(id => id === rule.id ? null : rule.id);
  }

  protected add() {
    this.expandedId.set(null);
    this.draftRule.set(this.emptyRule());
  }

  protected save(rule: ReleaseFilterRule) {
    const request = rule.id
      ? this.releaseFilterService.update(rule.id, rule)
      : this.releaseFilterService.create(rule);

    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      this.expandedId.set(null);
      this.draftRule.set(null);
      this.load();
    });
  }

  protected remove(rule: ReleaseFilterRule) {
    this.modalService.confirm$(
      {question: translate('settings.release-filters.confirm-delete', {name: rule.name})}, true)
      .pipe(
        switchMap(() => this.releaseFilterService.delete(rule.id)),
        takeUntilDestroyed(this.destroyRef),
      ).subscribe(() => this.load());
  }

  protected toggleEnabled(rule: ReleaseFilterRule) {
    const enabled = !rule.enabled;
    this.rules.update(rules => rules.map(r => r.id === rule.id ? {...r, enabled} : r));

    this.releaseFilterService.patch(rule.id, {enabled})
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({error: () => this.load()});
  }

  protected onDrop(event: CdkDragDrop<ReleaseFilterRule[]>) {
    if (event.previousIndex === event.currentIndex) return;

    const rules = [...this.rules()];
    moveItemInArray(rules, event.previousIndex, event.currentIndex);

    const changed = rules
      .map((rule, index) => ({rule, order: index}))
      .filter(x => x.rule.order !== x.order);

    this.rules.set(rules.map((rule, order) => ({...rule, order})));

    forkJoin(changed.map(c => this.releaseFilterService.patch(c.rule.id, {order: c.order})))
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({error: () => this.load()});
  }

  private load() {
    this.releaseFilterService.all(0, 1000)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(page => {
        this.rules.set(page.items);
        this.loaded.set(true);
      });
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
      order: this.rules().reduce((max, r) => Math.max(max, r.order), -1) + 1,
      enabled: true,
      provider: null,
      createdUtc: '',
      lastModifiedUtc: '',
    };
  }
}
