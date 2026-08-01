import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map } from 'rxjs';
import {
  Company,
  CompanyQuery,
  CompanySearchHit,
  CreateCompanyResult,
  NewCompany,
  Page,
} from '@domain/models/company.model';
import { CompanyRepositoryPort } from '@domain/ports/company-repository.port';
import { environment } from '@env/environment';
import { toAppError } from './problem-details';

/**
 * Driven adapter: implements the company port over the REST API.
 *
 * This is the only file in the frontend that knows the API's URLs, query
 * parameter names and JSON shapes. Everything above it works with the domain
 * model, so a contract change stops here.
 */
@Injectable()
export class CompanyHttpRepository implements CompanyRepositoryPort {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/api/companies`;

  create(company: NewCompany): Observable<CreateCompanyResult> {
    return this.http
      .post<CreateCompanyResult>(this.baseUrl, company)
      .pipe(catchError((error: HttpErrorResponse) => toAppError(error)));
  }

  getAll(): Observable<readonly Company[]> {
    return this.http
      .get<Company[]>(this.baseUrl)
      .pipe(catchError((error: HttpErrorResponse) => toAppError(error)));
  }

  getById(id: string): Observable<Company> {
    return this.http
      .get<Company>(`${this.baseUrl}/${encodeURIComponent(id)}`)
      .pipe(catchError((error: HttpErrorResponse) => toAppError(error)));
  }

  search(query: CompanyQuery): Observable<Page<CompanySearchHit>> {
    return this.http
      .get<Page<CompanySearchHit>>(`${this.baseUrl}/search`, { params: toParams(query) })
      .pipe(
        // Defensive: a missing items array would otherwise crash the template
        // rather than render an empty state.
        map((page) => ({ ...page, items: page.items ?? [] })),
        catchError((error: HttpErrorResponse) => toAppError(error)),
      );
  }

  update(id: string, company: NewCompany): Observable<Company> {
    return this.http
      .put<Company>(`${this.baseUrl}/${encodeURIComponent(id)}`, company)
      .pipe(catchError((error: HttpErrorResponse) => toAppError(error)));
  }

  remove(id: string): Observable<void> {
    return this.http
      .delete<void>(`${this.baseUrl}/${encodeURIComponent(id)}`)
      .pipe(catchError((error: HttpErrorResponse) => toAppError(error)));
  }
}

/**
 * Builds the query string, omitting anything blank. Sending `name=` would filter
 * on an empty string rather than not filtering at all.
 */
function toParams(query: CompanyQuery): HttpParams {
  let params = new HttpParams();

  const append = (key: string, value: string | number | undefined): void => {
    if (value === undefined || value === null || value === '') {
      return;
    }

    params = params.set(key, String(value));
  };

  append('name', query.name?.trim());
  append('domain', query.domain?.trim());
  append('q', query.q?.trim());
  append('minRelevance', query.minRelevance);
  append('sortBy', query.sortBy);
  append('sortDirection', query.sortDirection);
  append('page', query.page);
  append('pageSize', query.pageSize);

  return params;
}
