import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const authStore = inject(AuthStore);
  const token = authStore.accessToken();
  const isApiRequest = request.url.startsWith(`${API_BASE_URL}/api/`);
  const isRefreshRequest = request.url.endsWith('/api/auth/refresh');

  const authRequest = token && isApiRequest
    ? request.clone({
        setHeaders: { Authorization: `Bearer ${token}` },
        withCredentials: true
      })
    : request.clone({ withCredentials: isApiRequest });

  return next(authRequest).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status !== 401 || isRefreshRequest || !isApiRequest) {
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
