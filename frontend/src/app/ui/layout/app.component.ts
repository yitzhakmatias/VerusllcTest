import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatMenuModule } from '@angular/material/menu';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { filter, map, startWith } from 'rxjs';
import { AuthService } from '@application/services/auth.service';

/**
 * Application shell: fixed sidebar plus a top bar, in the Black Dashboard idiom.
 *
 * The shell is only rendered for authenticated routes — the login screen renders
 * standalone. That is decided here rather than in the router so there is one
 * place that knows what "signed in" looks like.
 */
@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatButtonModule, MatMenuModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (auth.isAuthenticated()) {
      <div class="shell">
        <aside class="sidebar">
          <div class="sidebar-brand">
            <span class="sidebar-mark">V</span>
            <span class="sidebar-title">Verus Companies</span>
          </div>

          <nav>
            <ul class="nav">
              <li>
                <a routerLink="/dashboard" routerLinkActive="active">
                  <span class="material-symbols-rounded" aria-hidden="true">dashboard</span>
                  Dashboard
                </a>
              </li>
              <li>
                <a routerLink="/companies" routerLinkActive="active">
                  <span class="material-symbols-rounded" aria-hidden="true">apartment</span>
                  Companies
                </a>
              </li>
            </ul>
          </nav>
        </aside>

        <div class="main">
          <header class="topbar">
            <h1>{{ pageTitle() }}</h1>

            <div class="topbar-right">
              <span>{{ auth.user()?.displayName }}</span>
              <button mat-icon-button [matMenuTriggerFor]="menu" aria-label="Account menu">
                <span class="material-symbols-rounded" aria-hidden="true">account_circle</span>
              </button>
              <mat-menu #menu="matMenu">
                <button mat-menu-item (click)="signOut()">
                  <span class="material-symbols-rounded" aria-hidden="true">logout</span>
                  <span>&nbsp;Sign out</span>
                </button>
              </mat-menu>
            </div>
          </header>

          <main class="content">
            <router-outlet />
          </main>
        </div>
      </div>
    } @else {
      <router-outlet />
    }
  `,
})
export class AppComponent {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /**
   * Derived from the router rather than pushed by each page, so a new route
   * cannot forget to set its own heading.
   */
  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
      startWith(this.router.url),
    ),
    { initialValue: this.router.url },
  );

  protected readonly pageTitle = computed(() =>
    this.url().startsWith('/dashboard') ? 'Dashboard' : 'Companies',
  );

  protected signOut(): void {
    this.auth.logout();
    void this.router.navigate(['/login']);
  }
}
