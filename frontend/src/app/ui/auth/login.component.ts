import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { AppError } from '@domain/models/app-error.model';
import { AuthService } from '@application/services/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="login-shell">
      <form class="login-card" [formGroup]="form" (ngSubmit)="submit()">
        <span class="login-mark">
          <span class="material-symbols-rounded" aria-hidden="true">lock</span>
        </span>

        <h1>Sign in</h1>
        <p class="lede">The Companies API requires a bearer token.</p>

        @if (expired()) {
          <div class="alert alert-warning" role="status">
            <span class="material-symbols-rounded" aria-hidden="true">schedule</span>
            <span>Your session expired. Please sign in again.</span>
          </div>
        }

        @if (error(); as err) {
          <div class="alert alert-danger" role="alert">
            <span class="material-symbols-rounded" aria-hidden="true">error</span>
            <span>{{ err.message }}</span>
          </div>
        }

        <mat-form-field appearance="fill">
          <mat-label>Username</mat-label>
          <input matInput formControlName="username" autocomplete="username" />
          @if (invalid('username')) {
            <mat-error>Username is required.</mat-error>
          }
        </mat-form-field>

        <mat-form-field appearance="fill">
          <mat-label>Password</mat-label>
          <input
            matInput
            type="password"
            formControlName="password"
            autocomplete="current-password"
          />
          @if (invalid('password')) {
            <mat-error>Password is required.</mat-error>
          }
        </mat-form-field>

        <button
          mat-flat-button
          class="btn-grad"
          type="submit"
          style="width:100%; margin-top:6px"
          [disabled]="busy()"
        >
          {{ busy() ? 'Signing in…' : 'Sign in' }}
        </button>

        <p class="login-hint">
          Demo accounts <code>admin</code> or <code>analyst</code><br />
          Password <code>Passw0rd!</code>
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

  protected invalid(control: 'username' | 'password'): boolean {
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
        const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl') ?? '/dashboard';
        void this.router.navigateByUrl(returnUrl);
      },
      error: (err: AppError) => {
        this.busy.set(false);
        this.error.set(err);
      },
    });
  }
}
