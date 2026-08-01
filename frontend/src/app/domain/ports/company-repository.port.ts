import { InjectionToken } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Company,
  CompanyQuery,
  CompanySearchHit,
  CreateCompanyResult,
  NewCompany,
  Page,
} from '../models/company.model';

/**
 * Driven port for company data.
 *
 * Declared as an interface plus an InjectionToken rather than an @Injectable
 * class: that is what makes the dependency point inward. The UI and the
 * application services depend on this token, and the HTTP adapter is bound to it
 * once at bootstrap. Swapping in a mock or an offline adapter is a one-line
 * provider change and no consumer is aware of it.
 */
export interface CompanyRepositoryPort {
  create(company: NewCompany): Observable<CreateCompanyResult>;

  getAll(): Observable<readonly Company[]>;

  getById(id: string): Observable<Company>;

  search(query: CompanyQuery): Observable<Page<CompanySearchHit>>;

  update(id: string, company: NewCompany): Observable<Company>;

  remove(id: string): Observable<void>;
}

export const COMPANY_REPOSITORY = new InjectionToken<CompanyRepositoryPort>(
  'CompanyRepositoryPort',
);
