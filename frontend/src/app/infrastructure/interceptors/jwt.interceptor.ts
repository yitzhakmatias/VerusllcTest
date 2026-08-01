import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { AuthService } from '@application/services/auth.service';
import { environment } from '@env/environment';

/**
 * Attaches the bearer token to outgoing API calls, and signs the user out if the
 * server rejects it.
 *
 * Doing this in one interceptor rather than per-service is what makes the JWT
 * handshake invisible to the rest of the application: no service builds an
 * Authorization header, and no component handles a 401.
 */
export const jwtInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  const token = auth.accessToken;

  // Only our own API gets the token. Blanket-attaching it would leak the
  // credential to any third-party host the app ever calls.
  const isApiRequest = request.url.startsWith(environment.apiBaseUrl);

  // The login endpoint is what mints the token, so it must not require one.
  const isLoginRequest = request.url.includes('/api/auth/login');

  const authorized =
    token && isApiRequest && !isLoginRequest
      ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
      : request;

  return next(authorized).pipe(
    catchError((error: HttpErrorResponse) => {
      // A 401 on an authenticated call means the token is expired or revoked.
      // Clearing it locally keeps the UI honest instead of leaving the user on a
      // screen that appears signed in but cannot load anything.
      if (error.status === 401 && isApiRequest && !isLoginRequest) {
        auth.logout();
        void router.navigate(['/login'], {
          queryParams: { returnUrl: router.url, expired: true },
        });
      }

      return throwError(() => error);
    }),
  );
};
