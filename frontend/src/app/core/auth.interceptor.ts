import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const authStore = inject(AuthStore);
  const token = authStore.accessToken();
  const isApiRequest = request.url.startsWith(`${API_BASE_URL}/api/`);
  // A wrong password or code has nothing to do with an old token, and a second try would count twice
  const isSignIn = /\/api\/auth\/(refresh|login)$/.test(request.url);

  const authRequest = token && isApiRequest
    ? request.clone({
        setHeaders: { Authorization: `Bearer ${token}` },
        withCredentials: true
      })
    : request.clone({ withCredentials: isApiRequest });

  return next(authRequest).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status !== 401 || isSignIn || !isApiRequest) {
        return throwError(() => error);
      }

      return from(authStore.refresh()).pipe(
        switchMap((newToken) => {
          if (!newToken) {
            return throwError(() => error);
          }

          return next(request.clone({
            setHeaders: { Authorization: `Bearer ${newToken}` },
            withCredentials: true
          }));
        })
      );
    })
  );
};
