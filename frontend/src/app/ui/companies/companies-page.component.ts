import { ChangeDetectionStrategy, Component } from '@angular/core';
import { CompanyFormComponent } from './company-form.component';
import { CompanyListComponent } from './company-list.component';

/** Composes the submission form and the results list onto one screen. */
@Component({
  selector: 'app-companies-page',
  standalone: true,
  imports: [CompanyFormComponent, CompanyListComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="grid grid-2">
      <app-company-form />
      <app-company-list />
    </div>
  `,
})
export class CompaniesPageComponent {}
