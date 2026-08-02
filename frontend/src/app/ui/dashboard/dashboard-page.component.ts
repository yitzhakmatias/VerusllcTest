import { DecimalPipe } from '@angular/common';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  effect,
  inject,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import Chart from 'chart.js/auto';
import { CompanyService } from '@application/services/company.service';

/**
 * Overview screen: headline figures and the relevance distribution.
 *
 * Everything shown here is derived from data the API actually returns — there
 * are no invented metrics. The figures come from the same signals that feed the
 * companies table, so the two screens can never disagree.
 */
@Component({
  selector: 'app-dashboard-page',
  standalone: true,
  imports: [DecimalPipe, RouterLink, MatButtonModule, MatProgressSpinnerModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="grid grid-stats">
      <div class="card">
        <div class="stat">
          <span class="stat-icon is-primary">
            <span class="material-symbols-rounded" aria-hidden="true">apartment</span>
          </span>
          <div>
            <p class="stat-label">Companies</p>
            <p class="stat-value">{{ stats().total }}</p>
          </div>
        </div>
        <div class="stat-foot">
          <span class="material-symbols-rounded" aria-hidden="true">database</span>
          Held in the in-memory store
        </div>
      </div>

      <div class="card">
        <div class="stat">
          <span class="stat-icon is-success">
            <span class="material-symbols-rounded" aria-hidden="true">target</span>
          </span>
          <div>
            <p class="stat-label">Average relevance</p>
            <p class="stat-value">{{ stats().averageRelevance | number: '1.2-2' }}</p>
          </div>
        </div>
        <div class="stat-foot">
          <span class="material-symbols-rounded" aria-hidden="true">rule</span>
          Acceptance threshold 0.55
        </div>
      </div>

      <div class="card">
        <div class="stat">
          <span class="stat-icon is-info">
            <span class="material-symbols-rounded" aria-hidden="true">verified</span>
          </span>
          <div>
            <p class="stat-label">Strong matches</p>
            <p class="stat-value">{{ stats().strong }}</p>
          </div>
        </div>
        <div class="stat-foot">
          <span class="material-symbols-rounded" aria-hidden="true">trending_up</span>
          Scoring 0.80 or above
        </div>
      </div>

      <div class="card">
        <div class="stat">
          <span class="stat-icon is-warning">
            <span class="material-symbols-rounded" aria-hidden="true">warning</span>
          </span>
          <div>
            <p class="stat-label">Weakest match</p>
            <p class="stat-value" style="font-size:15px">{{ stats().weakest ?? '—' }}</p>
          </div>
        </div>
        <div class="stat-foot">
          <span class="material-symbols-rounded" aria-hidden="true">search_insights</span>
          Closest to the threshold
        </div>
      </div>
    </section>

    <section class="card">
      <div class="card-head">
        <h2>Relevance distribution</h2>
        <p>How confidently each stored name matches its website domain.</p>
      </div>
      <div class="card-body">
        @if (companies.loading()) {
          <div class="state"><mat-spinner diameter="34" /></div>
        } @else if (companies.error(); as err) {
          <div class="alert alert-danger">
            <span class="material-symbols-rounded" aria-hidden="true">error</span>
            <span>{{ err.message }}</span>
          </div>
        } @else if (stats().total === 0) {
          <div class="state">
            <span class="material-symbols-rounded" aria-hidden="true">bar_chart</span>
            Nothing stored yet.
            <div style="margin-top:14px">
              <a mat-flat-button class="btn-grad" routerLink="/companies">Add a company</a>
            </div>
          </div>
        } @else {
          <div class="chart-wrap"><canvas #chart></canvas></div>
        }
      </div>
    </section>
  `,
})
export class DashboardPageComponent implements AfterViewInit, OnDestroy {
  protected readonly companies = inject(CompanyService);
  protected readonly stats = this.companies.stats;

  private readonly canvas = viewChild<ElementRef<HTMLCanvasElement>>('chart');
  private chart: Chart | null = null;

  constructor() {
    this.companies.load({ pageSize: 200, sortBy: 'relevance' });

    // Redraw whenever the underlying data or the canvas appears. The canvas is
    // inside an @if, so it does not exist during loading or the empty state.
    effect(() => {
      const bands = this.companies.relevanceBands();
      const element = this.canvas()?.nativeElement;

      if (element) {
        this.render(element, bands.labels, bands.counts);
      }
    });
  }

  ngAfterViewInit(): void {
    const element = this.canvas()?.nativeElement;

    if (element) {
      const bands = this.companies.relevanceBands();
      this.render(element, bands.labels, bands.counts);
    }
  }

  ngOnDestroy(): void {
    this.chart?.destroy();
  }

  private render(element: HTMLCanvasElement, labels: string[], counts: number[]): void {
    // Chart.js keeps a registry keyed by canvas; re-creating without destroying
    // leaves the old instance attached and leaks on every data change.
    this.chart?.destroy();

    const context = element.getContext('2d');

    if (!context) {
      return;
    }

    const fill = context.createLinearGradient(0, 0, 0, 260);
    fill.addColorStop(0, 'rgba(225, 78, 202, 0.85)');
    fill.addColorStop(1, 'rgba(186, 84, 245, 0.25)');

    this.chart = new Chart(context, {
      type: 'bar',
      data: {
        labels,
        datasets: [
          {
            label: 'Companies',
            data: counts,
            backgroundColor: fill,
            borderRadius: 6,
            maxBarThickness: 46,
          },
        ],
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        plugins: {
          legend: { display: false },
          tooltip: {
            backgroundColor: '#27293d',
            borderColor: 'rgba(255,255,255,0.12)',
            borderWidth: 1,
            padding: 10,
          },
        },
        scales: {
          x: {
            grid: { color: 'rgba(255,255,255,0.06)' },
            ticks: { color: 'rgba(255,255,255,0.45)', font: { size: 11 } },
          },
          y: {
            beginAtZero: true,
            // Counts are whole companies; fractional gridlines would be nonsense.
            ticks: {
              color: 'rgba(255,255,255,0.45)',
              font: { size: 11 },
              precision: 0,
              stepSize: 1,
            },
            grid: { color: 'rgba(255,255,255,0.06)' },
          },
        },
      },
    });
  }
}
