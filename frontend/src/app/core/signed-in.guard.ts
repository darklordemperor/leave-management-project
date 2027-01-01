import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthStore } from './auth.store';
import { UserRole } from './models';
import { NotificationStore } from './notification.store';

/**
 * Only for people who are signed in, and optionally only for some roles. This saves them from pages that cannot work for
 * them; the API checks everything again.
 */
export function signedIn(...roles: UserRole[]): CanActivateFn {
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

    const role = authStore.role();
    return roles.length === 0 || (role !== null && roles.includes(role)) || router.parseUrl('/dashboard');
  };
}
