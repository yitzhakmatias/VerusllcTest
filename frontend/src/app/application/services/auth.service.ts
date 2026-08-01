import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { AuthSession, Credentials } from '@domain/models/auth.model';
import { AUTH_GATEWAY, SESSION_STORAGE } from '@domain/ports/auth.port';

/**
 * Owns the session. Everything that needs to know whether the user is signed in
 * — the guard, the interceptor, the navbar — reads it from here, so there is a
 * single source of truth rather than several components each poking at storage.
 *
 * State is exposed as signals: reads are synchronous, which is what the HTTP
 * interceptor needs, and templates re-render without manual subscription
 * management.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly gateway = inject(AUTH_GATEWAY);
  private readonly storage = inject(SESSION_STORAGE);

  // Rehydrated on construction so a page refresh does not sign the user out.
  private readonly sessionSignal = signal<AuthSession | null>(this.storage.read());

  readonly session = this.sessionSignal.asReadonly();

  readonly user = computed(() => this.sessionSignal()?.user ?? null);

  readonly isAuthenticated = computed(() => {
    const session = this.sessionSignal();

    if (!session) {
      return false;
    }

    // An expired token is treated as no session at all. Checking here means the
    // guard redirects to the login page instead of letting the user click into a
    // screen that will only fail with a 401.
    return new Date(session.expiresAtUtc).getTime() > Date.now();
  });

  /** Read synchronously by the HTTP interceptor when attaching the header. */
  get accessToken(): string | null {
    return this.isAuthenticated() ? this.sessionSignal()!.accessToken : null;
  }

  login(credentials: Credentials): Observable<AuthSession> {
    return this.gateway.login(credentials).pipe(
      tap((session) => {
        this.storage.write(session);
        this.sessionSignal.set(session);
      }),
    );
  }

  logout(): void {
    this.storage.clear();
    this.sessionSignal.set(null);
  }
}
