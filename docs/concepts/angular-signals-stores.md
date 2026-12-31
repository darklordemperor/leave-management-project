# Angular Signals Stores

[README](../../README.md#architecture) · [Guide](../concepts.md#step-1-registration-and-login) · Frontend (Angular 22)

## How do Angular 22 signal stores manage sessions, leave requests, team availability, and notifications?

Instead of adding a heavy Redux/NgRx boilerplate layer for a focused four-screen application, the Angular 22 frontend keeps all shared state in four root-provided **signal stores** under `frontend/src/app/core/`: `AuthStore`, `LeaveRequestStore`, `TeamStore`, and `NotificationStore`. Each store exposes read-only `signal()` and `computed()` values that templates read directly, while mutating them through clean `async` methods using `inject()` dependency injection.

```mermaid
flowchart TD
    subgraph Core["frontend/src/app/core/ (Root Signal Stores)"]
        Auth["AuthStore\nsession, role, accessToken"]
        Leave["LeaveRequestStore\ncurrentRequests, nextCursor,\nsubmitting, lastError"]
        Team["TeamStore\navailability, fullDays (Set),\nlimit"]
        Notif["NotificationStore\nnotifications, unreadCount,\nSignalR HubConnection"]
    end
    Auth --> Notif
    Leave --> Emp["EmployeeLeaveComponent"]
    Team --> Emp
    Leave --> Mgr["ManagerRequestsComponent"]
    Team --> Mgr
    Notif --> Shell["App Shell Toolbar"]
    Auth --> Shell
```

## How the project implements it

[auth.store.ts · L8–24](../../frontend/src/app/core/auth.store.ts#L8-L24)

```ts
@Injectable({ providedIn: 'root' })
export class AuthStore {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private refreshing: Promise<string | null> | null = null;

  readonly session = signal<AuthSession | null>(null);
  readonly isAuthenticated = computed(() => this.session() !== null);
  readonly role = computed(() => this.session()?.role ?? null);
  readonly accessToken = computed(() => this.session()?.accessToken ?? null);

  async login(username: string, password: string): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<ApiResponse<AuthResponse>>(`${API_BASE_URL}/api/auth/login`, { username, password }, { withCredentials: true })
    );
    this.setSession(this.requireData(response), username);
  }
```

Derived values (`isAuthenticated`, `role`, `accessToken`) are `computed()` signals. When `session` updates on login or clears on logout, Angular automatically updates every dependent template and `effect()` (such as `RoleVisibleDirective`) without manual subscriptions.

[team.store.ts · L10–46](../../frontend/src/app/core/team.store.ts#L10-L46)

```ts
@Injectable({ providedIn: 'root' })
export class TeamStore {
  private readonly http = inject(HttpClient);
  private readonly authStore = inject(AuthStore);

  /** Null as long as it is not known, also after somebody else signed in. */
  readonly availability = linkedSignal<string | undefined, LeaveAvailability | null>({
    source: () => this.authStore.session()?.userId,
    computation: () => null
  });
  /** Only without a value to show: a refresh leaves the old one on the screen. */
  readonly availabilityLoading = signal(false);
  readonly fullDays = computed(() => new Set(this.availability()?.fullDays ?? []));
  /** Null means no limit, undefined that it is not known. */
  readonly limit = linkedSignal<string | undefined, number | null | undefined>({
    source: () => this.authStore.session()?.userId,
    computation: () => undefined
  });
  readonly limitLoading = signal(false);

  /** For the next year. Later days are only checked when the request is sent. */
  async loadAvailability(): Promise<void> {
    const from = new Date();
    const to = new Date(from);
    to.setDate(to.getDate() + 365);
    this.availabilityLoading.set(this.availability() === null);
    try {
      const response = await firstValueFrom(
        this.http.get<ApiResponse<LeaveAvailability>>(`${API_BASE_URL}/api/leave-availability`, {
          params: { from: toDateOnly(from), to: toDateOnly(to) }
        })
      );
      this.availability.set(response.data);
    } finally {
      this.availabilityLoading.set(false);
    }
  }
```

`TeamStore.fullDays` derives a `Set<string>` from the API's `fullDays` array so the Material date picker filter (`isFree`) performs O(1) membership lookups for every calendar cell it renders.

## What happens when it fails?

- **Browser reload**: `AuthStore.session` lives strictly in memory and is never written to `localStorage`. A reload resets it to `null`; the route guard `signedIn` then calls `/api/auth/refresh` with the HttpOnly cookie and restores it, or opens the login page when the cookie is no longer valid.
- **Notification startup failure**: `NotificationStore.start()` uses `Promise.allSettled([this.load(), this.connect()])` and retries SignalR connections silently so a temporary notification issue never blocks the rest of the app.

## What to check

```bash
cd frontend && npm test
```

Expected result: Vitest unit tests (`auth.store.spec.ts`, `leave-request.store.spec.ts`) verify signal state updates, error mapping, and session behavior.

Related · [Auth Interceptor and Refresh Sharing](auth-interceptor-and-refresh-sharing.md) · [Optimistic UI and Date Filtering](optimistic-ui-and-date-filtering.md)

---

Previous · [SignalR and Redis Backplane](signalr-and-redis-backplane.md) · Next · [Auth Interceptor and Refresh Sharing](auth-interceptor-and-refresh-sharing.md)
