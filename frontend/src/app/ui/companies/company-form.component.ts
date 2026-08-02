import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { messageForField } from '@domain/models/app-error.model';
import { CompanyService } from '@application/services/company.service';

/**
 * Submission form.
 *
 * Client-side validation is a convenience only — it mirrors the server's rules to
 * give instant feedback, but the server remains the authority, and its per-field
 * messages are surfaced under the matching input via `messageForField`.
 */
@Component({
  selector: 'app-company-form',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    DecimalPipe,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card">
      <div class="card-head">
        <h2>Add a company</h2>
        <p>The name must be recognisably related to the domain.</p>
      </div>

      <div class="card-body">
        <form [formGroup]="form" (ngSubmit)="submit()">
          @if (companies.lastResult(); as result) {
            <div class="alert alert-success" role="status">
              <span class="material-symbols-rounded" aria-hidden="true">check_circle</span>
              <span>
                <strong>{{ result.company.name }}</strong> was added — relevance
                {{ result.relevance.score | number: '1.2-2' }}
                (threshold {{ result.relevance.threshold | number: '1.2-2' }}).
                <ul class="signals">
                  @for (signal of result.relevance.signals; track signal.name) {
                    <li class="signal">
                      <code>{{ signal.name }}</code>
                      <b>{{ signal.score | number: '1.2-2' }}</b>
                      <span>{{ signal.detail }}</span>
                    </li>
                  }
                </ul>
              </span>
            </div>
          }

          @if (companies.error(); as err) {
            <div class="alert alert-danger" role="alert">
              <span class="material-symbols-rounded" aria-hidden="true">error</span>
              <span>{{ err.message }}</span>
            </div>
          }

          <mat-form-field appearance="fill">
            <mat-label>Company name</mat-label>
            <input matInput formControlName="name" placeholder="Contoso Manufacturing" />
            @if (nameError(); as message) {
              <mat-error>{{ message }}</mat-error>
            }
          </mat-form-field>

          <mat-form-field appearance="fill">
            <mat-label>Website URL</mat-label>
            <input matInput formControlName="websiteUrl" placeholder="https://www.contoso.com" />
            @if (websiteError(); as message) {
              <mat-error>{{ message }}</mat-error>
            }
          </mat-form-field>

          <div style="display:flex; gap:10px; margin-top:6px">
            <button
              mat-flat-button
              class="btn-grad"
              type="submit"
              [disabled]="companies.submitting()"
            >
              {{ companies.submitting() ? 'Submitting…' : 'Submit' }}
            </button>
            <button mat-stroked-button class="btn-ghost" type="button" (click)="reset()">
              Clear
            </button>
          </div>
        </form>
      </div>
    </section>
  `,
})
export class CompanyFormComponent {
  protected readonly companies = inject(CompanyService);
  private readonly fb = inject(FormBuilder);

  protected readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    websiteUrl: ['', [Validators.required, Validators.pattern(/^https?:\/\/.+\..+/i)]],
  });

  /** Server message wins when present; it is the authoritative rule. */
  protected nameError(): string | null {
    const fromServer = messageForField(this.companies.error(), 'name');

    if (fromServer) {
      return fromServer;
    }

    const control = this.form.controls.name;

    if (!control.invalid || !(control.dirty || control.touched)) {
      return null;
    }

    if (control.hasError('required')) {
      return 'Company name is required.';
    }

    if (control.hasError('minlength')) {
      return 'Company name must be at least 2 characters.';
    }

    return 'Company name is not valid.';
  }

  protected websiteError(): string | null {
    const fromServer = messageForField(this.companies.error(), 'websiteUrl');

    if (fromServer) {
      return fromServer;
    }

    const control = this.form.controls.websiteUrl;

    if (!control.invalid || !(control.dirty || control.touched)) {
      return null;
    }

    if (control.hasError('required')) {
      return 'Website URL is required.';
    }

    return 'Enter a full URL including https://, for example https://www.example.com';
  }

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const result = await this.companies.submit(this.form.getRawValue());

    if (result) {
      this.form.reset({ name: '', websiteUrl: '' });
    }
  }

  protected reset(): void {
    this.form.reset({ name: '', websiteUrl: '' });
    this.companies.clearFeedback();
  }
}
