import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { AuthService } from '@application/services/auth.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="navbar">
      <span class="brand">Verus Companies</span>

      @if (auth.isAuthenticated()) {
        <div class="navbar-right">
          <span class="muted">{{ auth.user()?.displayName }}</span>
          <button type="button" class="btn btn-small" (click)="signOut()">Sign out</button>
        </div>
      }
    </header>

    <main>
      <router-outlet />
    </main>
  `,
})
export class AppComponent {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected signOut(): void {
    this.auth.logout();
    void this.router.navigate(['/login']);
  }
}
