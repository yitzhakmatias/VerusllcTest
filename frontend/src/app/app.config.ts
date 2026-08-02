import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { AUTH_GATEWAY, SESSION_STORAGE } from '@domain/ports/auth.port';
import { COMPANY_REPOSITORY } from '@domain/ports/company-repository.port';
import { AuthHttpGateway } from '@infrastructure/http/auth-http.gateway';
import { CompanyHttpRepository } from '@infrastructure/http/company-http.repository';
import { jwtInterceptor } from '@infrastructure/interceptors/jwt.interceptor';
import { LocalSessionStorage } from '@infrastructure/storage/local-session.storage';
import { routes } from './app.routes';

/**
 * Composition root for the frontend hexagon.
 *
 * This is the one place where a port is bound to an adapter. Pointing
 * COMPANY_REPOSITORY at an in-memory fake — for a demo, an offline mode or a
 * test — is a single line here, and no component or service changes.
 */
export const appConfig: ApplicationConfig = {
  providers: [
    // Zone.js change detection is kept rather than going zoneless: components are
    // OnPush and read signals, so they update either way, and this keeps the setup
    // working with the standard Karma/zone.js test harness without extra wiring.
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withInterceptors([jwtInterceptor])),

    // No animations provider: Angular Material 22 no longer depends on
    // @angular/animations — its transitions are pure CSS. Adding
    // provideAnimationsAsync() here would pull in a package this app does not need.

    // Driven adapters bound to their ports.
    { provide: COMPANY_REPOSITORY, useClass: CompanyHttpRepository },
    { provide: AUTH_GATEWAY, useClass: AuthHttpGateway },
    { provide: SESSION_STORAGE, useClass: LocalSessionStorage },
  ],
};
