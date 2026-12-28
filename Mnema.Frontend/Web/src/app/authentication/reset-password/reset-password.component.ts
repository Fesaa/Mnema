import {ChangeDetectionStrategy, Component, ElementRef, OnInit, signal, viewChild} from '@angular/core';
import {RouterLink} from '@angular/router';
import {TranslocoDirective} from "@jsverse/transloco";

const MIN_PASSWORD_LENGTH = 8;

type ResetError = 'invalid_key' | 'weak' | 'mismatch';

@Component({
  selector: 'app-reset-password',
  imports: [
    RouterLink,
    TranslocoDirective
  ],
  templateUrl: './reset-password.component.html',
  styleUrl: './reset-password.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ResetPasswordComponent implements OnInit {
  private readonly resetKey = viewChild.required<ElementRef<HTMLInputElement>>('resetKey');
  private readonly password = viewChild.required<ElementRef<HTMLInputElement>>('password');
  private readonly confirmPassword = viewChild.required<ElementRef<HTMLInputElement>>('confirmPassword');

  readonly error = signal<ResetError | null>(null);
  readonly isSubmitting = signal(false);

  ngOnInit(): void {
    const error = new URLSearchParams(window.location.search).get('error');
    if (error === 'invalid_key' || error === 'weak') {
      this.error.set(error);
    }
  }

  onSubmit(event: SubmitEvent): void {
    const error = this.validate();
    this.error.set(error);

    if (error) {
      event.preventDefault();
      return;
    }

    this.isSubmitting.set(true);
  }

  private validate(): ResetError | null {
    const password = this.password().nativeElement.value;

    if (!this.resetKey().nativeElement.value.trim()) return 'invalid_key';
    if (password.length < MIN_PASSWORD_LENGTH) return 'weak';
    if (password !== this.confirmPassword().nativeElement.value) return 'mismatch';

    return null;
  }
}
