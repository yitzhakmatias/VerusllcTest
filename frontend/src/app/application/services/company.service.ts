import { Injectable, computed, inject, signal } from '@angular/core';
import { finalize } from 'rxjs';
import { AppError } from '@domain/models/app-error.model';
import {
  Company,
  CompanyQuery,
  CompanySearchHit,
  CreateCompanyResult,
  NewCompany,
  Page,
} from '@domain/models/company.model';
import { COMPANY_REPOSITORY } from '@domain/ports/company-repository.port';

/**
 * Company use cases plus the view state they produce.
 *
 * Components call methods here and render signals; they never call HTTP
 * themselves and never handle an error response. That keeps the components
 * declarative and means the loading/error/empty behaviour is defined once
 * instead of being re-implemented per screen.
 */
@Injectable({ providedIn: 'root' })
export class CompanyService {
  private readonly repository = inject(COMPANY_REPOSITORY);

  private readonly resultsSignal = signal<readonly CompanySearchHit[]>([]);
  private readonly totalCountSignal = signal(0);
  private readonly loadingSignal = signal(false);
  private readonly submittingSignal = signal(false);
  private readonly errorSignal = signal<AppError | null>(null);
  private readonly lastResultSignal = signal<CreateCompanyResult | null>(null);
  private readonly querySignal = signal<CompanyQuery>({});

  readonly results = this.resultsSignal.asReadonly();
  readonly totalCount = this.totalCountSignal.asReadonly();
  readonly loading = this.loadingSignal.asReadonly();
  readonly submitting = this.submittingSignal.asReadonly();
  readonly error = this.errorSignal.asReadonly();
  readonly lastResult = this.lastResultSignal.asReadonly();
  readonly query = this.querySignal.asReadonly();

  /**
   * True only when a completed load produced nothing. Distinguishing this from
   * "still loading" is what stops the UI flashing "no companies found" during
   * the first request.
   */
  readonly isEmpty = computed(
    () => !this.loadingSignal() && this.resultsSignal().length === 0,
  );

  readonly hasResults = computed(() => this.resultsSignal().length > 0);

  /**
   * Dashboard figures, derived from whatever is currently loaded rather than
   * fetched from a separate endpoint. Keeping this a computed signal means the
   * stat cards and the chart cannot drift out of step with the table below them.
   */
  readonly stats = computed(() => {
    const companies = this.resultsSignal().map((hit) => hit.company);
    const total = companies.length;

    if (total === 0) {
      return { total: 0, averageRelevance: 0, strong: 0, weakest: null as string | null };
    }

    const sum = companies.reduce((acc, company) => acc + company.relevanceScore, 0);
    const sorted = [...companies].sort((a, b) => a.relevanceScore - b.relevanceScore);

    return {
      total,
      averageRelevance: sum / total,
      strong: companies.filter((company) => company.relevanceScore >= 0.8).length,
      weakest: sorted[0]?.name ?? null,
    };
  });

  /**
   * Counts of companies per relevance band, for the distribution chart.
   * Bands are fixed so the x-axis stays stable as records are added.
   */
  readonly relevanceBands = computed(() => {
    const labels = ['0.5–0.6', '0.6–0.7', '0.7–0.8', '0.8–0.9', '0.9–1.0'];
    const counts = [0, 0, 0, 0, 0];

    for (const { company } of this.resultsSignal()) {
      // Anything stored cleared the 0.55 threshold, so the first band starts at 0.5.
      const index = Math.min(4, Math.max(0, Math.floor(company.relevanceScore * 10) - 5));
      counts[index] += 1;
    }

    return { labels, counts };
  });

  /** Submits a new company. Resolves to null on failure; the error signal carries the detail. */
  submit(company: NewCompany): Promise<CreateCompanyResult | null> {
    this.submittingSignal.set(true);
    this.errorSignal.set(null);
    this.lastResultSignal.set(null);

    return new Promise((resolve) => {
      this.repository
        .create(company)
        .pipe(finalize(() => this.submittingSignal.set(false)))
        .subscribe({
          next: (result) => {
            this.lastResultSignal.set(result);

            // Refresh so the new record appears in the list without the user
            // having to reload the page.
            this.load(this.querySignal());
            resolve(result);
          },
          error: (error: AppError) => {
            this.errorSignal.set(error);
            resolve(null);
          },
        });
    });
  }

  /** Loads a page of companies matching the query. */
  load(query: CompanyQuery = {}): void {
    this.querySignal.set(query);
    this.loadingSignal.set(true);
    this.errorSignal.set(null);

    this.repository
      .search(query)
      .pipe(finalize(() => this.loadingSignal.set(false)))
      .subscribe({
        next: (page: Page<CompanySearchHit>) => {
          this.resultsSignal.set(page.items);
          this.totalCountSignal.set(page.totalCount);
        },
        error: (error: AppError) => {
          this.errorSignal.set(error);
          this.resultsSignal.set([]);
          this.totalCountSignal.set(0);
        },
      });
  }

  remove(company: Company): void {
    this.errorSignal.set(null);

    this.repository.remove(company.id).subscribe({
      next: () => this.load(this.querySignal()),
      error: (error: AppError) => this.errorSignal.set(error),
    });
  }

  clearFeedback(): void {
    this.errorSignal.set(null);
    this.lastResultSignal.set(null);
  }
}
