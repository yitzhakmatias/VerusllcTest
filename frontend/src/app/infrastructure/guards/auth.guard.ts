import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '@application/services/auth.service';

/**
 * Blocks routes that need a session, remembering where the user was headed so
 * login can send them back there.
 *
 * This is convenience, not security: the API enforces authorization on every
 * endpoint regardless of what the client allows.
 */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.isAuthenticated()) {
    return true;
  }

  return router.createUrlTree(['/login'], {
    queryParams: { returnUrl: state.url },
  });
};

/** Keeps an already-signed-in user off the login page. */
export const anonymousOnlyGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return auth.isAuthenticated() ? router.createUrlTree(['/companies']) : true;
};
