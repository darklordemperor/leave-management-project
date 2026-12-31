# Frontend

Angular 22 client for the Employee Leave Management System. It uses standalone components, Angular Material, and Angular Signals for state.

## Prerequisites

- A Node.js version supported by Angular CLI 22 (the Docker image is built with `node:26-alpine`)
- For `npm start`, the backend running at `http://localhost:5199` (`dotnet run --project backend/LeaveManagement.API`)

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

Run end-to-end tests with Playwright (against a running stack at `http://localhost:4200`):

```bash
npm run e2e
```

## API and Realtime

- The API has the same address as the app, so there is no CORS. In Docker, Nginx forwards `/api` and `/hubs` (`nginx.conf.template`); with `npm start`, the dev server does (`proxy.conf.json`).
- `auth.interceptor.ts` attaches the Bearer token to API calls. On a `401` it calls `/api/auth/refresh` once and retries the request.
- The session (access token, role) lives only in memory in `AuthStore`. After a page reload the route guard signs in again with the refresh cookie (`/api/auth/refresh`).
- `NotificationStore` connects to the SignalR hub at `/hubs/notifications` and listens for `ReceiveNotification`. It uses WebSockets without negotiation, so that several backends work without sticky sessions, and connects again when a backend stops.

## Structure

| Path | Contents |
| --- | --- |
| `src/app/core/` | `api.ts`, `models.ts`, `auth.interceptor.ts`, `signed-in.guard.ts`, and signal stores: `AuthStore`, `LeaveRequestStore`, `NotificationStore`, `TeamStore` |
| `src/app/auth/` | Login and registration pages (registration includes the optional manager username) |
| `src/app/dashboard/` | Dashboard with one part per role: days left and upcoming leave, waiting requests, or the number of users |
| `src/app/employee/` | Employee leave requests: days left, what a request costs, submit without full days, and the list with the reason of a rejection and a cancel button |
| `src/app/manager/` | Manager request review, the reject dialog, and the leave limit of the team |
| `src/app/admin/` | HR admin users and activity log |
| `src/app/shared/` | Leave rows and types, `app-list-state` (loading, failed, or empty), skeletons for loading, confirm dialog, date functions and pipes, `leaveStatus` pipe, `appRoleVisible` directive |

## Routes

| Path | Page | Who |
| --- | --- | --- |
| `/auth/login` | Login | Everybody |
| `/auth/register` | Register | Everybody |
| `/dashboard` | Dashboard (default) | Signed in |
| `/team/calendar` | Team leave calendar | Signed in |
| `/employee/leave` | Employee leave requests | Employee |
| `/manager/requests` | Manager review queue | Manager |
| `/admin/users` | HR admin area | HRAdmin |

The guard `signedIn(role?)` sends people without a session to the login, and people with another role to the dashboard. The menu in `app.ts` and `appRoleVisible` on the dashboard show only what fits the role. This is for convenience: the API enforces authorization.

## Conventions

- Standalone components only. Do not add NgModules.
- Use `inject()` for dependencies instead of constructor injection.
- Keep shared state in signal-based stores under `core/`.
- Colors come from the Material theme in `styles.scss` (`--mat-sys-...`). `color="warn"` does nothing in Material 3; use the class `danger` for what takes something away.
- While something loads, show its shape and not a spinner: `app-list-state` does it for lists (`[columns]` for tables), `app-stat` for numbers, and `app-skeleton` for everything else. Give it the size of the real content, so that nothing jumps. `app-page-skeleton` has the shape of every page, for the moment after a reload; a new page needs a case there.
- Show a skeleton only when there is nothing to show yet. A refresh leaves the old content on the screen.
- Shadows are `--app-shadow-card`, `--app-shadow-bar`, and `--app-shadow-float` in `styles.scss`. A menu in the top bar needs the class `toolbar-menu`, so that it opens below the bar.
- Buttons stay enabled when a form is incomplete. A click then shows at every field what is missing.
- Show dates with `leavePeriod` or `readableDates` ("7 Jan 2027"), not as the API sends them.
