import {ChangeDetectionStrategy, Component, computed, inject, linkedSignal, model, signal} from '@angular/core';
import {toObservable, toSignal} from "@angular/core/rxjs-interop";
import {applyEach, form, FormField, pattern, required, validate} from "@angular/forms/signals";
import {TranslocoDirective} from "@jsverse/transloco";
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {catchError, debounceTime, finalize, map, of, switchMap} from "rxjs";
import {
  EmptyGuid,
  ReleaseProfile,
  ReleaseProfileTestResult,
  ReleaseSource,
  ReleaseVerdict,
  RuleField,
  TestReleaseProfile
} from "@mnema/_models/settings/release-profile";
import {ReleaseProfileService} from "@mnema/_services/release-profile.service";
import {ToastService} from "@mnema/_services/toast.service";
import {
  ReleaseRuleComponent
} from "@mnema/settings/settings/_components/release-profiles-settings/_components/release-rule/release-rule.component";
import {
  effectLabel,
  effectPill,
  fromDraft,
  highestScore,
  newRule,
  RuleDraft,
  ruleProblem,
  scoreLabel,
  toDraft
} from "@mnema/settings/settings/_components/release-profiles-settings/release-rules";
import {trackEdits} from "@mnema/shared/form/form-edits";
import {wholeNumber} from "@mnema/shared/validators";
import {FormFieldComponent} from "@mnema/shared/form/form-field/form-field.component";
import {SaveBarComponent} from "@mnema/shared/form/save-bar/save-bar.component";

type TestOutcome = { result?: ReleaseProfileTestResult; error?: string };

const BytesPerMegabyte = 1024 * 1024;

@Component({
  selector: 'app-edit-release-profile-modal',
  imports: [
    TranslocoDirective,
    FormField,
    FormFieldComponent,
    ReleaseRuleComponent,
    SaveBarComponent,
  ],
  templateUrl: './edit-release-profile-modal.component.html',
  styleUrl: './edit-release-profile-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EditReleaseProfileModalComponent {

  private readonly modal = inject(NgbActiveModal);
  private readonly profileService = inject(ReleaseProfileService);
  private readonly toastService = inject(ToastService);

  profile = model.required<ReleaseProfile>();

  private readonly saved = computed(() => {
    const {id, rules, ...values} = this.profile();
    return {...values, rules: rules.map(toDraft)};
  });
  protected readonly draft = linkedSignal(() => this.saved());

  protected readonly form = form(this.draft, path => {
    required(path.name);
    pattern(path.name, /\S/);

    required(path.minimumScore);
    wholeNumber(path.minimumScore);

    // Only matters when upgrades are on, and can't be lower than the minimum score
    validate(path.upgradeUntilScore, ({value, valueOf}) => {
      if (!valueOf(path.upgradesEnabled)) return undefined;

      const score: number | null = value();
      const minimum = valueOf(path.minimumScore) ?? 0;
      if (score === null) return {kind: 'required'};
      if (!Number.isInteger(score)) return {kind: 'wholeNumber'};
      return score < minimum ? {kind: 'min', min: minimum} : undefined;
    });

    applyEach(path.rules, rule => validate(rule, ({value}) => ruleProblem(value()) ? {kind: 'rule'} : undefined));
  });
  protected readonly edits = trackEdits(() => this.form, this.saved);

  protected readonly openRule = signal<number | null>(null);
  protected readonly saving = signal(false);
  protected readonly isNew = computed(() => this.profile().id === EmptyGuid);

  protected readonly highestScore = computed(() => highestScore(this.draft().rules));
  protected readonly unreachable = computed(() => this.draft().minimumScore > this.highestScore());

  protected readonly fileName = signal('');
  protected readonly releaseTitle = signal('');
  protected readonly fileSize = signal(0);
  protected readonly usesReleaseTitle = computed(() => this.usesField(RuleField.ReleaseTitle));
  protected readonly usesFileSize = computed(() => this.usesField(RuleField.FileSize));

  protected readonly knownGroups = toSignal(
    this.profileService.getKnownGroups().pipe(catchError(() => of([]))),
    {initialValue: [] as string[]},
  );

  // Rules that aren't finished yet are left out
  private readonly testRequest = computed<TestReleaseProfile | null>(() => {
    const draft = this.draft();
    if (!this.fileName().trim() || !Number.isInteger(draft.minimumScore)) return null;

    return {
      profile: this.toProfile({...draft, rules: draft.rules.filter(r => !ruleProblem(r))}),
      fileName: this.fileName().trim(),
      releaseTitle: this.usesReleaseTitle() ? this.releaseTitle().trim() : '',
      fileSize: this.usesFileSize() ? Math.round(this.fileSize() * BytesPerMegabyte) : 0,
    };
  });

  protected readonly test = toSignal(
    toObservable(this.testRequest).pipe(
      debounceTime(250),
      switchMap(request => request === null ? of(null) : this.profileService.test(request).pipe(
        map((result): TestOutcome => ({result})),
        catchError(err => of<TestOutcome>({error: err.error?.message ?? err.message})),
      )),
    ),
    {initialValue: null},
  );

  protected readonly ReleaseSource = ReleaseSource;
  protected readonly ReleaseVerdict = ReleaseVerdict;
  protected readonly effectLabel = effectLabel;
  protected readonly effectPill = effectPill;
  protected readonly scoreLabel = scoreLabel;

  protected toggleRule(key: number) {
    this.openRule.update(open => open === key ? null : key);
  }

  protected addRule() {
    const rule = newRule();
    this.setRules(rules => [...rules, rule]);
    this.openRule.set(rule.key);
  }

  protected updateRule(index: number, rule: RuleDraft) {
    this.setRules(rules => rules.map((current, i) => i === index ? rule : current));
  }

  protected removeRule(index: number) {
    this.setRules(rules => rules.filter((_, i) => i !== index));
  }

  private setRules(update: (rules: RuleDraft[]) => RuleDraft[]) {
    this.draft.update(draft => ({...draft, rules: update(draft.rules)}));
  }

  protected verdictClass(verdict: ReleaseVerdict) {
    switch (verdict) {
      case ReleaseVerdict.Accepted:
        return '';
      case ReleaseVerdict.BelowMinimum:
        return 'below-minimum';
      case ReleaseVerdict.Rejected:
        return 'rejected';
    }
  }

  protected close() {
    this.modal.dismiss();
  }

  protected save() {
    if (!this.form().valid()) return;

    const profile = this.toProfile(this.draft());
    this.saving.set(true);
    this.profileService.save(profile).pipe(
      finalize(() => this.saving.set(false)),
    ).subscribe({
      next: () => {
        this.toastService.successLoco('settings.release-profiles.toasts.save', {}, {name: profile.name});
        this.modal.close(true);
      },
      // The interceptor shows the message
      error: () => {},
    });
  }

  private toProfile(value: Omit<ReleaseProfile, 'id' | 'rules'> & { rules: RuleDraft[] }): ReleaseProfile {
    return {
      ...value,
      id: this.profile().id,
      name: value.name.trim(),
      // Not validated while upgrades are off
      upgradeUntilScore: Number.isInteger(value.upgradeUntilScore) ? value.upgradeUntilScore : 0,
      rules: value.rules.map(fromDraft),
    };
  }

  private usesField(field: RuleField) {
    return this.draft().rules.some(r => r.enabled && r.conditions.some(c => c.field === field));
  }
}
