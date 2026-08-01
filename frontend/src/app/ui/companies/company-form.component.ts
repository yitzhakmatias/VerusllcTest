import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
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
  imports: [ReactiveFormsModule, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form class="card" [formGroup]="form" (ngSubmit)="submit()">
      <h2>Add a company</h2>

      @if (success(); as result) {
        <div class="alert alert-success" role="status">
          <strong>{{ result.company.name }}</strong> was added.
          Relevance {{ result.relevance.score | number: '1.2-2' }}
          (threshold {{ result.relevance.threshold | number: '1.2-2' }}).
          <details>
            <summary>Why it was accepted</summary>
            <ul class="signals">
              @for (signal of result.relevance.signals; track signal.name) {
                <li>
                  <code>{{ signal.name }}</code>
                  <span class="score">{{ signal.score | number: '1.2-2' }}</span>
                  <span class="detail">{{ signal.detail }}</span>
                </li>
              }
            </ul>
          </details>
        </div>
      }

      @if (serverError(); as err) {
        <div class="alert alert-error" role="alert">{{ err.message }}</div>
      }

      <label class="field">
        <span>Company name</span>
        <input
          type="text"
          formControlName="name"
          placeholder="Contoso Manufacturing"
          [class.invalid]="isInvalid('name')"
        />
        @if (isInvalid('name')) {
          <small class="error">{{ nameError() }}</small>
        }
      </label>

      <label class="field">
        <span>Website URL</span>
        <input
          type="url"
          formControlName="websiteUrl"
          placeholder="https://www.contoso.com"
          [class.invalid]="isInvalid('websiteUrl')"
        />
        @if (isInvalid('websiteUrl')) {
          <small class="error">{{ websiteError() }}</small>
        }
      </label>

      <p class="muted hint">
        The name must be recognisably related to the domain — "Contoso" for
        contoso.com is accepted, "Contoso" for google.com is not.
      </p>

      <div class="actions">
        <button type="submit" class="btn btn-primary" [disabled]="companies.submitting()">
          {{ companies.submitting() ? 'Submitting…' : 'Submit' }}
        </button>
        <button type="button" class="btn" (click)="reset()">Clear</button>
      </div>
    </form>
  `,
})
export class CompanyFormComponent {
  protected readonly companies = inject(CompanyService);
  private readonly fb = inject(FormBuilder);

  protected readonly success = this.companies.lastResult;
  protected readonly serverError = signal(this.companies.error());

  protected readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(200)]],
    websiteUrl: ['', [Validators.required, Validators.pattern(/^https?:\/\/.+\..+/i)]],
  });

  protected isInvalid(control: 'name' | 'websiteUrl'): boolean {
    const field = this.form.controls[control];
    const locallyInvalid = field.invalid && (field.dirty || field.touched);

    return locallyInvalid || messageForField(this.companies.error(), control) !== null;
  }

  protected nameError(): string {
    const fromServer = messageForField(this.companies.error(), 'name');

    if (fromServer) {
      return fromServer;
    }

    const control = this.form.controls.name;

    if (control.hasError('required')) {
      return 'Company name is required.';
    }

    if (control.hasError('minlength')) {
      return 'Company name must be at least 2 characters.';
    }

    return 'Company name is not valid.';
  }

  protected websiteError(): string {
    const fromServer = messageForField(this.companies.error(), 'websiteUrl');

    if (fromServer) {
      return fromServer;
    }

    const control = this.form.controls.websiteUrl;

    if (control.hasError('required')) {
      return 'Website URL is required.';
    }

    return 'Enter a full URL including https://, for example https://www.example.com';
  }

  protected async submit(): Promise<void> {
    this.serverError.set(null);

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
