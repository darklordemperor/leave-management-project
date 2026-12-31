# Auth Interceptor and Refresh Sharing

[README](../../README.md#architecture) · [Guide](../concepts.md#step-1-registration-and-login) · Frontend (Angular 22)

## How does the HTTP interceptor retry `401` responses while sharing a single refresh request?

When Suda opens the Employee Leave page after her 60-minute access token expires, the page fires **two** API calls simultaneously (`GET /api/leave-requests` and `GET /api/leave-availability`). Both return `401 Unauthorized`. Because the backend rotates refresh tokens so each token works **only once**, if both failed calls independently called `POST /api/auth/refresh`, the second one would fail with `401 INVALID_REFRESH_TOKEN` and kick Suda back to the login screen.

`authInterceptor` attaches the Bearer token and `withCredentials: true` to every `/api/` request. On a `401`, it delegates to `AuthStore.refresh()`, which **coalesces concurrent callers onto a single in-flight `Promise`** (`this.refreshing ??= ...`). Once the single refresh resolves with the new access token, all waiting requests retry once with the fresh Bearer header.

```mermaid
sequenceDiagram
    participant C1 as GET /api/leave-requests
    participant C2 as GET /api/leave-availability
    participant Int as authInterceptor
    participant AS as AuthStore.refresh()
    participant API as POST /api/auth/refresh

    C1->>Int: Expired Bearer token -> 401
    C2->>Int: Expired Bearer token -> 401
    Int->>AS: refresh() (call 1)
    AS->>API: Single refresh request (HttpOnly cookie)
    Int->>AS: refresh() (call 2 — reuses same Promise)
    API-->>AS: 200 OK (new accessToken + rotated cookie)
    AS-->>Int: Resolves both callers with newToken
    Int->>C1: Retry with new Bearer token -> 200 OK
    Int->>C2: Retry with new Bearer token -> 200 OK
```

## How the project implements it

[auth.interceptor.ts · L7–40](../../frontend/src/app/core/auth.interceptor.ts#L7-L40)

```ts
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
```

Checking `isRefreshRequest` prevents an infinite loop if `/api/auth/refresh` itself returns `401`. Calling `next(request.clone(...))` (not re-entering the interceptor recursively) ensures each failed request retries at most once.

[auth.store.ts · L42–61](../../frontend/src/app/core/auth.store.ts#L42-L61)

```ts
  /** Requests that fail at the same time share one refresh, because a refresh token works only once. */
  refresh(): Promise<string | null> {
    this.refreshing ??= this.requestNewTokens().finally(() => (this.refreshing = null));
    return this.refreshing;
  }

  private async requestNewTokens(): Promise<string | null> {
    try {
      const response = await firstValueFrom(
        this.http.post<ApiResponse<AuthResponse>>(`${API_BASE_URL}/api/auth/refresh`, {}, { withCredentials: true })
      );
      const auth = this.requireData(response);
      this.setSession(auth, this.session()?.username ?? this.readTokenClaim(auth.accessToken, 'username'));
      return auth.accessToken;
    } catch {
      this.clear();
      await this.router.navigateByUrl('/auth/login');
      return null;
    }
  }
```

The nullish coalescing assignment `this.refreshing ??= ...` guarantees single-flight execution within the browser tab, and `.finally(() => (this.refreshing = null))` clears the slot once the renewal settles.

## What happens when it fails?

- **Refresh token expired or revoked**: `requestNewTokens()` catches the error, clears `AuthStore`, navigates to `/auth/login`, and resolves `null`, letting the original `401` propagate cleanly.
- **Limitation across separate browser tabs**: Coalescing is per-tab in memory; two separate browser tabs sharing the same HttpOnly cookie that refresh at the exact same instant can still race on rotation.

## What to check

```bash
cd frontend && npm test
```

Expected result: `auth.store.spec.ts` passes, verifying token refresh coalescing and logout cleanup.

Related · [Refresh Token Rotation](refresh-token-rotation.md) · [Angular Signals Stores](angular-signals-stores.md)

---

Previous · [Angular Signals Stores](angular-signals-stores.md) · Next · [Role Visibility and Routing](role-visibility-and-routing.md)
