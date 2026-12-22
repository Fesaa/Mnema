import {ChangeDetectionStrategy, Component, computed, inject, model, OnInit, signal} from '@angular/core';
import {takeUntilDestroyed, toObservable, toSignal} from "@angular/core/rxjs-interop";
import {
  AbstractControl,
  FormArray,
  FormControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators
} from "@angular/forms";
import {TranslocoDirective} from "@jsverse/transloco";
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {catchError, debounceTime, finalize, map, merge, of, switchMap} from "rxjs";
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
import {FormFieldComponent} from "@mnema/shared/form/form-field/form-field.component";
import {SaveBarComponent} from "@mnema/shared/form/save-bar/save-bar.component";

type TestOutcome = { result?: ReleaseProfileTestResult; error?: string };

const BytesPerMegabyte = 1024 * 1024;

function wholeNumber({value}: AbstractControl): ValidationErrors | null {
  return value === null || Number.isInteger(value) ? null : {wholeNumber: true};
}

/** Only matters when upgrades are on, and can't be lower than the minimum score */
function upgradeUntil(control: AbstractControl): ValidationErrors | null {
  if (!control.parent?.get('upgradesEnabled')?.value) return null;

  const minimum = control.parent.get('minimumScore')?.value ?? 0;
  return Validators.required(control) ?? wholeNumber(control) ?? Validators.min(minimum)(control);
}

function validRule({value}: AbstractControl): ValidationErrors | null {
  const problem = ruleProblem(value);
  return problem && {rule: problem};
}

@Component({
  selector: 'app-edit-release-profile-modal',
  imports: [
    TranslocoDirective,
    ReactiveFormsModule,
    FormFieldComponent,
    ReleaseRuleComponent,
    SaveBarComponent,
  ],
  templateUrl: './edit-release-profile-modal.component.html',
  styleUrl: './edit-release-profile-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EditReleaseProfileModalComponent implements OnInit {

  private readonly modal = inject(NgbActiveModal);
  private readonly profileService = inject(ReleaseProfileService);
  private readonly toastService = inject(ToastService);
  private readonly fb = inject(NonNullableFormBuilder);

  profile = model.required<ReleaseProfile>();

  protected readonly form = this.fb.group({
    name: this.fb.control('', [Validators.required, Validators.pattern(/\S/)]),
    isDefault: this.fb.control(false),
    minimumScore: this.fb.control(0, [Validators.required, wholeNumber]),
    upgradesEnabled: this.fb.control(false),
    upgradeUntilScore: this.fb.control(0, [upgradeUntil]),
    rules: new FormArray<FormControl<RuleDraft>>([]),
  });
  private readonly draft = toSignal(this.form.valueChanges.pipe(map(() => this.form.getRawValue())), {
    initialValue: this.form.getRawValue(),
  });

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

  constructor() {
    const {minimumScore, upgradesEnabled, upgradeUntilScore} = this.form.controls;

    merge(minimumScore.valueChanges, upgradesEnabled.valueChanges).pipe(
      takeUntilDestroyed(),
    ).subscribe(() => upgradeUntilScore.updateValueAndValidity());
  }

  ngOnInit() {
    const {id, rules, ...values} = this.profile();
    this.form.patchValue(values);
    rules.forEach(rule => this.form.controls.rules.push(this.ruleControl(toDraft(rule))));
  }

  protected toggleRule(key: number) {
    this.openRule.update(open => open === key ? null : key);
  }

  protected addRule() {
    const rule = newRule();
    const control = this.ruleControl(rule);
    control.markAsDirty();
    this.form.controls.rules.push(control);
    this.openRule.set(rule.key);
  }

  protected updateRule(control: FormControl<RuleDraft>, rule: RuleDraft) {
    control.markAsDirty();
    control.setValue(rule);
  }

  protected removeRule(index: number) {
    this.form.controls.rules.markAsDirty();
    this.form.controls.rules.removeAt(index);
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
    if (!this.form.valid) return;

    const profile = this.toProfile(this.form.getRawValue());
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

  private ruleControl(rule: RuleDraft) {
    return this.fb.control(rule, [validRule]);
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
