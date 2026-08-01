import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AppError } from '@domain/models/app-error.model';
import { AuthService } from '@application/services/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="auth-shell">
      <form class="card auth-card" [formGroup]="form" (ngSubmit)="submit()">
        <h1>Sign in</h1>
        <p class="muted">The Companies API requires a bearer token.</p>

        @if (expired()) {
          <div class="alert alert-warn" role="status">
            Your session expired. Please sign in again.
          </div>
        }

        @if (error(); as err) {
          <div class="alert alert-error" role="alert">{{ err.message }}</div>
        }

        <label class="field">
          <span>Username</span>
          <input
            type="text"
            formControlName="username"
            autocomplete="username"
            placeholder="admin"
          />
          @if (showError('username')) {
            <small class="error">Username is required.</small>
          }
        </label>

        <label class="field">
          <span>Password</span>
          <input
            type="password"
            formControlName="password"
            autocomplete="current-password"
            placeholder="Passw0rd!"
          />
          @if (showError('password')) {
            <small class="error">Password is required.</small>
          }
        </label>

        <button type="submit" class="btn btn-primary" [disabled]="busy()">
          {{ busy() ? 'Signing in…' : 'Sign in' }}
        </button>

        <p class="muted hint">
          Demo accounts: <code>admin</code> / <code>analyst</code>, password
          <code>Passw0rd!</code>
        </p>
      </form>
    </div>
  `,
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly fb = inject(FormBuilder);

  protected readonly busy = signal(false);
  protected readonly error = signal<AppError | null>(null);
  protected readonly expired = signal(
    this.route.snapshot.queryParamMap.get('expired') === 'true',
  );

  protected readonly form = this.fb.nonNullable.group({
    username: ['', Validators.required],
    password: ['', Validators.required],
  });

  protected showError(control: 'username' | 'password'): boolean {
    const field = this.form.controls[control];
    return field.invalid && (field.dirty || field.touched);
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    this.expired.set(false);

    this.auth.login(this.form.getRawValue()).subscribe({
      next: () => {
        this.busy.set(false);

        // Return the user to wherever the guard intercepted them.
        const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl') ?? '/companies';
        void this.router.navigateByUrl(returnUrl);
      },
      error: (err: AppError) => {
        this.busy.set(false);
        this.error.set(err);
      },
    });
  }
}
