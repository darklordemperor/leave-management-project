import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthStore } from './auth.store';
import { UserRole } from './models';
import { NotificationStore } from './notification.store';

/**
 * Only for people who are signed in, and optionally only for one role. This saves them from pages that cannot work for
 * them; the API checks everything again.
 */
export function signedIn(role?: UserRole): CanActivateFn {
  return async () => {
    const authStore = inject(AuthStore);
    const notificationStore = inject(NotificationStore);
    const router = inject(Router);

    if (!authStore.isAuthenticated()) {
      // After a reload the cookie still signs in. Without a valid one this opens the sign-in page
      if (!(await authStore.refresh())) {
        return false;
      }
      void notificationStore.start();
    }

    return !role || authStore.role() === role || router.parseUrl('/dashboard');
  };
}
