import { InjectionToken } from '@angular/core';
import { Observable } from 'rxjs';
import { AuthSession, Credentials, UserProfile } from '../models/auth.model';

/** Driven port for authenticating against the backend. */
export interface AuthGatewayPort {
  login(credentials: Credentials): Observable<AuthSession>;

  /** Validates a stored token against the server and returns the current profile. */
  me(): Observable<UserProfile>;
}

export const AUTH_GATEWAY = new InjectionToken<AuthGatewayPort>('AuthGatewayPort');

/**
 * Driven port for persisting the session between page loads.
 *
 * Abstracted rather than calling localStorage directly so the storage mechanism
 * is a decision made once, in one adapter — and so tests do not have to touch
 * real browser storage.
 */
export interface SessionStoragePort {
  read(): AuthSession | null;
  write(session: AuthSession): void;
  clear(): void;
}

export const SESSION_STORAGE = new InjectionToken<SessionStoragePort>('SessionStoragePort');
