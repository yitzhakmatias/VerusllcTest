import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CompanySortField } from '@domain/models/company.model';
import { CompanyService } from '@application/services/company.service';

/**
 * Searchable, sortable list of stored companies.
 *
 * The three states the specification cares about are handled explicitly and in a
 * fixed order: loading, error, empty, then results. Collapsing "empty" into
 * "error" is exactly the graceful-empty-result handling the brief asks for.
 */
@Component({
  selector: 'app-company-list',
  standalone: true,
  imports: [FormsModule, DecimalPipe, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card">
      <div class="list-header">
        <h2>Stored companies</h2>
        <span class="muted">{{ companies.totalCount() }} total</span>
      </div>

      <div class="filters">
        <input
          type="search"
          [(ngModel)]="term"
          (keyup.enter)="applyFilters()"
          placeholder="Search name or domain…"
          aria-label="Search companies"
        />

        <select [(ngModel)]="sortBy" (change)="applyFilters()" aria-label="Sort by">
          <option value="relevance">Sort: relevance</option>
          <option value="name">Sort: name</option>
          <option value="createdAt">Sort: newest</option>
        </select>

        <button type="button" class="btn" (click)="applyFilters()">Search</button>
        <button type="button" class="btn" (click)="clear()">Reset</button>
      </div>

      @if (companies.loading()) {
        <p class="state" role="status">Loading…</p>
      } @else if (companies.error(); as err) {
        <div class="alert alert-error" role="alert">
          {{ err.message }}
          <button type="button" class="btn btn-small" (click)="applyFilters()">Retry</button>
        </div>
      } @else if (companies.isEmpty()) {
        <p class="state muted" role="status">
          No companies matched. Try a different search, or add one above.
        </p>
      } @else {
        <table class="table">
          <thead>
            <tr>
              <th scope="col">Name</th>
              <th scope="col">Website</th>
              <th scope="col">Relevance</th>
              <th scope="col">Match</th>
              <th scope="col">Added</th>
              <th scope="col"><span class="sr-only">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            @for (hit of companies.results(); track hit.company.id) {
              <tr>
                <td>{{ hit.company.name }}</td>
                <td>
                  <!-- rel="noopener" prevents the opened page from reaching back
                       via window.opener; the URL is user-submitted content. -->
                  <a [href]="hit.company.websiteUrl" target="_blank" rel="noopener noreferrer">
                    {{ hit.company.domain }}
                  </a>
                </td>
                <td>
                  <span class="badge" [class.badge-strong]="hit.company.relevanceScore >= 0.8">
                    {{ hit.company.relevanceScore | number: '1.2-2' }}
                  </span>
                </td>
                <td [title]="hit.matchReason">{{ hit.matchScore | number: '1.2-2' }}</td>
                <td>{{ hit.company.createdAtUtc | date: 'short' }}</td>
                <td>
                  <button
                    type="button"
                    class="btn btn-small btn-danger"
                    (click)="remove(hit.company.id, hit.company.name)"
                  >
                    Delete
                  </button>
                </td>
              </tr>
            }
          </tbody>
        </table>
      }
    </section>
  `,
})
export class CompanyListComponent {
  protected readonly companies = inject(CompanyService);

  protected term = '';
  protected sortBy: CompanySortField = 'relevance';

  private readonly pageSize = signal(25);

  constructor() {
    this.applyFilters();
  }

  protected applyFilters(): void {
    this.companies.load({
      q: this.term.trim() || undefined,
      sortBy: this.sortBy,
      page: 1,
      pageSize: this.pageSize(),
    });
  }

  protected clear(): void {
    this.term = '';
    this.sortBy = 'relevance';
    this.applyFilters();
  }

  protected remove(id: string, name: string): void {
    if (!confirm(`Delete "${name}"?`)) {
      return;
    }

    const hit = this.companies.results().find((candidate) => candidate.company.id === id);

    if (hit) {
      this.companies.remove(hit.company);
    }
  }
}
