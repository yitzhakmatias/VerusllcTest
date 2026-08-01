import { TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { appError } from '@domain/models/app-error.model';
import { AuthSession, Credentials, UserProfile } from '@domain/models/auth.model';
import {
  AUTH_GATEWAY,
  AuthGatewayPort,
  SESSION_STORAGE,
  SessionStoragePort,
} from '@domain/ports/auth.port';
import { AuthService } from './auth.service';

const user: UserProfile = {
  username: 'admin',
  displayName: 'Verus Administrator',
  roles: ['admin', 'user'],
};

function session(expiresAtUtc: string): AuthSession {
  return { accessToken: 'jwt-value', tokenType: 'Bearer', expiresAtUtc, user };
}

function inOneHour(): string {
  return new Date(Date.now() + 3_600_000).toISOString();
}

function anHourAgo(): string {
  return new Date(Date.now() - 3_600_000).toISOString();
}

class StubGateway implements AuthGatewayPort {
  result: AuthSession | null = session(inOneHour());
  shouldFail = false;

  login(_credentials: Credentials): Observable<AuthSession> {
    return this.shouldFail
      ? throwError(() => appError('unauthorized', 'Invalid username or password.'))
      : of(this.result!);
  }

  me(): Observable<UserProfile> {
    return of(user);
  }
}

class StubStorage implements SessionStoragePort {
  stored: AuthSession | null = null;

  read(): AuthSession | null {
    return this.stored;
  }

  write(value: AuthSession): void {
    this.stored = value;
  }

  clear(): void {
    this.stored = null;
  }
}

function build(storage: StubStorage, gateway: StubGateway): AuthService {
  TestBed.resetTestingModule();
  TestBed.configureTestingModule({
    providers: [
      AuthService,
      { provide: AUTH_GATEWAY, useValue: gateway },
      { provide: SESSION_STORAGE, useValue: storage },
    ],
  });

  return TestBed.inject(AuthService);
}

describe('AuthService', () => {
  let storage: StubStorage;
  let gateway: StubGateway;

  beforeEach(() => {
    storage = new StubStorage();
    gateway = new StubGateway();
  });

  it('starts unauthenticated when nothing is stored', () => {
    const service = build(storage, gateway);

    expect(service.isAuthenticated()).toBeFalse();
    expect(service.accessToken).toBeNull();
  });

  it('rehydrates a valid stored session so a refresh does not sign the user out', () => {
    storage.stored = session(inOneHour());

    const service = build(storage, gateway);

    expect(service.isAuthenticated()).toBeTrue();
    expect(service.user()?.username).toBe('admin');
  });

  it('treats an expired stored session as no session', () => {
    // The guard should redirect to login rather than let the user reach a screen
    // that can only fail with a 401.
    storage.stored = session(anHourAgo());

    const service = build(storage, gateway);

    expect(service.isAuthenticated()).toBeFalse();
    expect(service.accessToken).toBeNull();
  });

  it('persists the session on a successful login', (done) => {
    const service = build(storage, gateway);

    service.login({ username: 'admin', password: 'Passw0rd!' }).subscribe(() => {
      expect(service.isAuthenticated()).toBeTrue();
      expect(service.accessToken).toBe('jwt-value');
      expect(storage.stored).not.toBeNull();
      done();
    });
  });

  it('stores nothing when login fails', (done) => {
    gateway.shouldFail = true;
    const service = build(storage, gateway);

    service.login({ username: 'admin', password: 'wrong' }).subscribe({
      error: () => {
        expect(service.isAuthenticated()).toBeFalse();
        expect(storage.stored).toBeNull();
        done();
      },
    });
  });

  it('clears both memory and storage on logout', (done) => {
    const service = build(storage, gateway);

    service.login({ username: 'admin', password: 'Passw0rd!' }).subscribe(() => {
      service.logout();

      expect(service.isAuthenticated()).toBeFalse();
      expect(service.user()).toBeNull();
      expect(storage.stored).toBeNull();
      done();
    });
  });
});
