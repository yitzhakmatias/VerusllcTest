/**
 * Domain models for the frontend hexagon.
 *
 * These types describe what the application talks about, not what the server
 * happens to send. HTTP adapters map wire payloads onto them, so a change to the
 * API contract is absorbed in one adapter rather than rippling through every
 * component that renders a company.
 */

export interface Company {
  readonly id: string;
  readonly name: string;
  readonly websiteUrl: string;
  readonly domain: string;
  /** Name-to-URL relevance recorded when the record was accepted, in [0,1]. */
  readonly relevanceScore: number;
  readonly createdAtUtc: string;
  readonly updatedAtUtc: string;
}

/** A search result: the company plus why it ranked where it did. */
export interface CompanySearchHit {
  readonly company: Company;
  readonly matchScore: number;
  readonly matchReason: string;
}

/** One contributing factor to a relevance decision. */
export interface RelevanceSignal {
  readonly name: string;
  readonly score: number;
  readonly weight: number;
  readonly detail: string;
}

/** The server's explanation of why a submission was accepted or rejected. */
export interface RelevanceReport {
  readonly score: number;
  readonly threshold: number;
  readonly isRelevant: boolean;
  readonly strategy: string;
  readonly signals: readonly RelevanceSignal[];
}

export interface CreateCompanyResult {
  readonly company: Company;
  readonly relevance: RelevanceReport;
}

export interface NewCompany {
  readonly name: string;
  readonly websiteUrl: string;
}

export type CompanySortField = 'relevance' | 'name' | 'createdAt';
export type SortDirection = 'asc' | 'desc';

export interface CompanyQuery {
  readonly name?: string;
  readonly domain?: string;
  readonly q?: string;
  readonly minRelevance?: number;
  readonly sortBy?: CompanySortField;
  readonly sortDirection?: SortDirection;
  readonly page?: number;
  readonly pageSize?: number;
}

export interface Page<T> {
  readonly items: readonly T[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
  readonly totalPages: number;
  readonly hasPreviousPage: boolean;
  readonly hasNextPage: boolean;
}
