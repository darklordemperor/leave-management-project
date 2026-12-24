# Frontend

Angular 22 client for the Employee Leave Management System. It uses standalone components, Angular Material, and Angular Signals for state.

## Prerequisites

- A Node.js version supported by Angular CLI 22 (the Docker image uses `node:26-alpine`)
- The backend API running at `http://localhost:8080`

## Commands

Install dependencies:

```bash
npm ci
```

Start the dev server at `http://localhost:4200`:

```bash
npm start
```

Build to `dist/`:

```bash
npm run build
```

Run unit tests with Vitest:

```bash
npm test
```

End-to-end tests are not set up.

## API and Realtime

- The API base URL is hard-coded as `API_BASE_URL` in `src/app/core/api.ts`. Change it there if the backend runs on another host or port.
- The backend CORS policy only allows `http://localhost:4200`.
- `auth.interceptor.ts` attaches the Bearer token to API calls. On a `401` it calls `/api/auth/refresh` once and retries the request.
- The session (access token, role) lives in memory in `AuthStore` and is not restored on startup, so a page reload signs the user out.
- `NotificationStore` connects to the SignalR hub at `/hubs/notifications` and listens for `ReceiveNotification`.

## Structure

| Path | Contents |
| --- | --- |
| `src/app/core/` | `api.ts`, `models.ts`, `auth.interceptor.ts`, and signal stores: `AuthStore`, `LeaveRequestStore`, `NotificationStore` |
| `src/app/auth/` | Login and registration pages (registration includes the optional manager username) |
| `src/app/dashboard/` | Dashboard |
| `src/app/employee/` | Employee leave requests: submit and list (the UI has no cancel action yet; the API supports it) |
| `src/app/manager/` | Manager request review and the reject dialog |
| `src/app/admin/` | HR admin users and activity log |
| `src/app/shared/` | `daysCount` and `leaveStatus` pipes, `appRoleVisible` directive |

## Routes

| Path | Page |
| --- | --- |
| `/auth/login` | Login |
| `/auth/register` | Register |
| `/dashboard` | Dashboard (default) |
| `/employee/leave` | Employee leave requests |
| `/manager/requests` | Manager review queue |
| `/admin/users` | HR admin area |

Routes have no route guards. Role-based visibility is handled in the UI with `appRoleVisible`, and the API enforces authorization.

## Conventions

- Standalone components only. Do not add NgModules.
- Use `inject()` for dependencies instead of constructor injection.
- Keep shared state in signal-based stores under `core/`.
