import { TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { AppError, appError } from '@domain/models/app-error.model';
import {
  Company,
  CompanyQuery,
  CompanySearchHit,
  CreateCompanyResult,
  NewCompany,
  Page,
} from '@domain/models/company.model';
import { COMPANY_REPOSITORY, CompanyRepositoryPort } from '@domain/ports/company-repository.port';
import { CompanyService } from './company.service';

function company(overrides: Partial<Company> = {}): Company {
  return {
    id: 'c1',
    name: 'Contoso',
    websiteUrl: 'https://contoso.com/',
    domain: 'contoso.com',
    relevanceScore: 0.93,
    createdAtUtc: '2026-01-15T09:30:00Z',
    updatedAtUtc: '2026-01-15T09:30:00Z',
    ...overrides,
  };
}

function page(items: CompanySearchHit[]): Page<CompanySearchHit> {
  return {
    items,
    page: 1,
    pageSize: 25,
    totalCount: items.length,
    totalPages: 1,
    hasPreviousPage: false,
    hasNextPage: false,
  };
}

/**
 * A hand-written stub rather than a spy object: substituting the port is trivial
 * precisely because the service depends on an interface token, which is the
 * property the hexagonal split is meant to give us.
 */
class StubRepository implements CompanyRepositoryPort {
  searchResult: Page<CompanySearchHit> = page([]);
  createResult: CreateCompanyResult | null = null;
  failure: AppError | null = null;
  removeCalledWith: string | null = null;

  create(_c: NewCompany): Observable<CreateCompanyResult> {
    return this.failure ? throwError(() => this.failure) : of(this.createResult!);
  }

  getAll(): Observable<readonly Company[]> {
    return of([]);
  }

  getById(_id: string): Observable<Company> {
    return of(company());
  }

  search(_query: CompanyQuery): Observable<Page<CompanySearchHit>> {
    return this.failure ? throwError(() => this.failure) : of(this.searchResult);
  }

  update(_id: string, _c: NewCompany): Observable<Company> {
    return of(company());
  }

  remove(id: string): Observable<void> {
    this.removeCalledWith = id;
    return this.failure ? throwError(() => this.failure) : of(undefined);
  }
}

describe('CompanyService', () => {
  let repository: StubRepository;
  let service: CompanyService;

  beforeEach(() => {
    repository = new StubRepository();

    TestBed.configureTestingModule({
      providers: [
        CompanyService,
        { provide: COMPANY_REPOSITORY, useValue: repository },
      ],
    });

    service = TestBed.inject(CompanyService);
  });

  it('starts empty and not loading', () => {
    expect(service.results()).toEqual([]);
    expect(service.loading()).toBeFalse();
    expect(service.error()).toBeNull();
  });

  it('publishes results after a successful load', () => {
    repository.searchResult = page([
      { company: company(), matchScore: 1, matchReason: 'Exact name match.' },
    ]);

    service.load({ q: 'contoso' });

    expect(service.results().length).toBe(1);
    expect(service.totalCount()).toBe(1);
    expect(service.loading()).toBeFalse();
  });

  it('reports empty only once loading has finished', () => {
    // Guards against the UI flashing "no results" while the first request is
    // still in flight.
    repository.searchResult = page([]);

    service.load();

    expect(service.loading()).toBeFalse();
    expect(service.isEmpty()).toBeTrue();
  });

  it('captures the error and clears results when a load fails', () => {
    repository.failure = appError('network', 'API unreachable');

    service.load();

    expect(service.error()?.kind).toBe('network');
    expect(service.results()).toEqual([]);
    expect(service.totalCount()).toBe(0);
  });

  it('exposes the relevance report after a successful submit', async () => {
    repository.createResult = {
      company: company(),
      relevance: {
        score: 0.93,
        threshold: 0.55,
        isRelevant: true,
        strategy: 'domain-similarity/v1',
        signals: [{ name: 'direct-match', score: 1, weight: 0.45, detail: 'exact' }],
      },
    };

    const result = await service.submit({ name: 'Contoso', websiteUrl: 'https://contoso.com' });

    expect(result).not.toBeNull();
    expect(service.lastResult()?.relevance.isRelevant).toBeTrue();
    expect(service.error()).toBeNull();
  });

  it('resolves to null and records the error when a submit fails', async () => {
    repository.failure = appError('validation', 'Name is not relevant to the URL.', [
      { field: 'name', messages: ['Name is not relevant to the URL.'] },
    ]);

    const result = await service.submit({ name: 'Contoso', websiteUrl: 'https://google.com' });

    expect(result).toBeNull();
    expect(service.error()?.kind).toBe('validation');
    expect(service.error()?.fieldErrors[0].field).toBe('name');
  });

  it('clears the submitting flag even when the request fails', async () => {
    repository.failure = appError('unknown', 'boom');

    await service.submit({ name: 'Contoso', websiteUrl: 'https://contoso.com' });

    expect(service.submitting()).toBeFalse();
  });

  it('delegates deletion to the repository', () => {
    service.remove(company({ id: 'to-delete' }));

    expect(repository.removeCalledWith).toBe('to-delete');
  });

  it('clears feedback on request', () => {
    repository.failure = appError('unknown', 'boom');
    service.load();
    expect(service.error()).not.toBeNull();

    service.clearFeedback();

    expect(service.error()).toBeNull();
    expect(service.lastResult()).toBeNull();
  });
});
