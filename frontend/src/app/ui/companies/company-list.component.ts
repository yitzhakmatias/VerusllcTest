import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { CompanySearchHit, CompanySortField } from '@domain/models/company.model';
import { CompanyService } from '@application/services/company.service';

/**
 * Searchable list of stored companies.
 *
 * The four states the specification cares about are handled explicitly and in a
 * fixed order: loading, error, empty, then results. Collapsing "empty" into
 * "error" is exactly the graceful-empty-result handling the brief asks for.
 */
@Component({
  selector: 'app-company-list',
  standalone: true,
  imports: [
    FormsModule,
    DecimalPipe,
    DatePipe,
    MatTableModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatButtonModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card">
      <div class="card-head">
        <h2>Stored companies</h2>
        <p>{{ companies.totalCount() }} total — ordered by how well each matches your search.</p>
      </div>

      <div class="card-body">
        <div style="display:flex; gap:12px; flex-wrap:wrap; align-items:baseline">
          <mat-form-field appearance="fill" style="flex:1 1 260px">
            <mat-label>Search name or domain</mat-label>
            <input
              matInput
              type="search"
              [(ngModel)]="term"
              (keyup.enter)="applyFilters()"
              placeholder="contoso"
            />
          </mat-form-field>

          <mat-form-field appearance="fill" style="flex:0 0 180px">
            <mat-label>Sort by</mat-label>
            <mat-select [(ngModel)]="sortBy" (selectionChange)="applyFilters()">
              <mat-option value="relevance">Relevance</mat-option>
              <mat-option value="name">Name</mat-option>
              <mat-option value="createdAt">Newest</mat-option>
            </mat-select>
          </mat-form-field>

          <div style="display:flex; gap:10px; padding-bottom:20px">
            <button mat-flat-button class="btn-grad" type="button" (click)="applyFilters()">
              Search
            </button>
            <button mat-stroked-button class="btn-ghost" type="button" (click)="clear()">
              Reset
            </button>
          </div>
        </div>

        @if (companies.loading()) {
          <div class="state"><mat-spinner diameter="34" /></div>
        } @else if (companies.error(); as err) {
          <div class="alert alert-danger" role="alert">
            <span class="material-symbols-rounded" aria-hidden="true">error</span>
            <span>{{ err.message }}</span>
          </div>
        } @else if (companies.isEmpty()) {
          <div class="state" role="status">
            <span class="material-symbols-rounded" aria-hidden="true">search_off</span>
            No companies matched. Try a different search, or add one above.
          </div>
        } @else {
          <div class="table-scroll">
            <table mat-table [dataSource]="rows()">
              <ng-container matColumnDef="name">
                <th mat-header-cell *matHeaderCellDef>Name</th>
                <td mat-cell *matCellDef="let hit" class="cell-name">{{ hit.company.name }}</td>
              </ng-container>

              <ng-container matColumnDef="domain">
                <th mat-header-cell *matHeaderCellDef>Website</th>
                <td mat-cell *matCellDef="let hit">
                  <!-- rel="noopener" prevents the opened page from reaching back
                       via window.opener; the URL is user-submitted content. -->
                  <a
                    class="cell-link"
                    [href]="hit.company.websiteUrl"
                    target="_blank"
                    rel="noopener noreferrer"
                  >{{ hit.company.domain }}</a>
                </td>
              </ng-container>

              <ng-container matColumnDef="relevance">
                <th mat-header-cell *matHeaderCellDef>Relevance</th>
                <td mat-cell *matCellDef="let hit">
                  <span
                    class="score"
                    [class.is-strong]="hit.company.relevanceScore >= 0.8"
                    [class.is-weak]="hit.company.relevanceScore < 0.65"
                    matTooltip="Name-to-URL score recorded when this record was accepted"
                  >{{ hit.company.relevanceScore | number: '1.2-2' }}</span>
                </td>
              </ng-container>

              <ng-container matColumnDef="match">
                <th mat-header-cell *matHeaderCellDef>Match</th>
                <td mat-cell *matCellDef="let hit">
                  <span class="score" [matTooltip]="hit.matchReason">
                    {{ hit.matchScore | number: '1.2-2' }}
                  </span>
                </td>
              </ng-container>

              <ng-container matColumnDef="created">
                <th mat-header-cell *matHeaderCellDef>Added</th>
                <td mat-cell *matCellDef="let hit">
                  {{ hit.company.createdAtUtc | date: 'short' }}
                </td>
              </ng-container>

              <ng-container matColumnDef="actions">
                <th mat-header-cell *matHeaderCellDef aria-label="Actions"></th>
                <td mat-cell *matCellDef="let hit">
                  <button
                    mat-icon-button
                    type="button"
                    aria-label="Delete company"
                    (click)="remove(hit)"
                  >
                    <span
                      class="material-symbols-rounded"
                      style="color:var(--bd-danger)"
                      aria-hidden="true"
                    >delete</span>
                  </button>
                </td>
              </ng-container>

              <tr mat-header-row *matHeaderRowDef="columns"></tr>
              <tr mat-row *matRowDef="let row; columns: columns"></tr>
            </table>
          </div>
        }
      </div>
    </section>
  `,
})
export class CompanyListComponent {
  protected readonly companies = inject(CompanyService);

  protected readonly columns = ['name', 'domain', 'relevance', 'match', 'created', 'actions'];

  protected term = '';
  protected sortBy: CompanySortField = 'relevance';

  /** mat-table needs a mutable array; the service exposes a readonly signal. */
  protected readonly rows = computed<CompanySearchHit[]>(() => [...this.companies.results()]);

  constructor() {
    this.applyFilters();
  }

  protected applyFilters(): void {
    this.companies.load({
      q: this.term.trim() || undefined,
      sortBy: this.sortBy,
      page: 1,
      pageSize: 25,
    });
  }

  protected clear(): void {
    this.term = '';
    this.sortBy = 'relevance';
    this.applyFilters();
  }

  protected remove(hit: CompanySearchHit): void {
    if (confirm(`Delete "${hit.company.name}"?`)) {
      this.companies.remove(hit.company);
    }
  }
}
