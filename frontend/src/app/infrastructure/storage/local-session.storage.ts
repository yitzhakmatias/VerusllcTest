import { Injectable } from '@angular/core';
import { AuthSession } from '@domain/models/auth.model';
import { SessionStoragePort } from '@domain/ports/auth.port';

const STORAGE_KEY = 'verus.companies.session';

/**
 * Driven adapter: persists the session in localStorage so a page refresh does
 * not sign the user out.
 *
 * Every access is wrapped in try/catch. Storage throws in private-browsing modes
 * and when the quota is exceeded, and an unusable store should degrade to
 * "no saved session" rather than break the application at bootstrap.
 *
 * Note the trade-off: localStorage is readable by any script on the origin, so
 * this is appropriate for an exercise but a production system holding sensitive
 * data would prefer an httpOnly refresh cookie with an in-memory access token.
 */
@Injectable()
export class LocalSessionStorage implements SessionStoragePort {
  read(): AuthSession | null {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);

      if (!raw) {
        return null;
      }

      const parsed = JSON.parse(raw) as AuthSession;

      // Guard against a truncated or hand-edited entry.
      if (!parsed?.accessToken || !parsed?.expiresAtUtc) {
        this.clear();
        return null;
      }

      return parsed;
    } catch {
      return null;
    }
  }

  write(session: AuthSession): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    } catch {
      // Session simply will not survive a refresh; not worth breaking the login.
    }
  }

  clear(): void {
    try {
      localStorage.removeItem(STORAGE_KEY);
    } catch {
      // Nothing useful to do.
    }
  }
}
