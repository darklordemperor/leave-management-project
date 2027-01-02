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

Run unit tests with Vitest. With `npm test -- --coverage` they also write a coverage report to `coverage/`:

```bash
npm test
```

Run end-to-end tests with Playwright (against a running stack at `http://localhost:4200`, or `E2E_BASE_URL`, and its Mailpit at `http://localhost:8025`, or `E2E_MAILPIT_URL`). Install its browsers once with `npx playwright install chromium firefox webkit`, and set higher rate limits as in the root README:

```bash
npm run e2e
```

Every test runs in Chromium, Firefox, WebKit, and on a phone; `npm run e2e -- --project phone` runs only one of them. They run at the same time and share one leave policy, which `e2e/global.setup.ts` sets and puts back: a test must not change it for itself. Open pages with `e2e/navigation.ts`, because on a phone they are in the menu.

`e2e/hr-and-accessibility.spec.ts` also checks every page with axe against WCAG 2.1 AA, light and dark. Add a new page to its lists.

## API and Realtime

- The API has the same address as the app, so there is no CORS. In Docker, Nginx forwards `/api` and `/hubs` (`nginx.conf.template`); with `npm start`, the dev server does (`proxy.conf.json`).
- `auth.interceptor.ts` attaches the Bearer token to API calls. On a `401` it calls `/api/auth/refresh` once and retries the request.
- The session (access token, role) lives only in memory in `AuthStore`. After a page reload the route guard signs in again with the refresh cookie (`/api/auth/refresh`).
- `NotificationStore` connects to the SignalR hub at `/hubs/notifications` and listens for `ReceiveNotification`. It uses WebSockets without negotiation, so that several backends work without sticky sessions, and connects again when a backend stops.

## Installed App

- `public/manifest.json` and `public/icons/` make the app installable, and `public/sw.js` shows `offline.html` without a connection and the push messages. `main.ts` starts it only in a production build.
- The service worker keeps only the offline page and its icon, never the app or an answer of the API. Change the number in `CACHE` when one of these files changes.
- `PushStore` remembers in the browser who turned the notifications on. They end when this user signs out, or somebody else signs in.

## Structure

| Path | Contents |
| --- | --- |
| `src/app/core/` | `api.ts`, `models.ts`, `auth.interceptor.ts`, `signed-in.guard.ts`, and signal stores: `AuthStore`, `LeaveRequestStore`, `NotificationStore`, `TeamStore`, `LeaveDraftStore`, `PushStore`, `ThemeStore`, `I18nStore`; the Thai texts are in `i18n.th.ts` |
| `src/app/auth/` | Login (also with a company account), registration (first the invitation code, then the rest), and the two pages for a forgotten password |
| `src/app/dashboard/` | Dashboard with one part per role: days left and upcoming leave, waiting requests, or the number of users |
| `src/app/employee/` | Own leave requests: days left, what a request costs in each year, the balance history, submit without full days, drafts, and the list with the reason of a rejection, a cancel button, the dialog to ask for the cancellation of approved leave, and time off for overtime |
| `src/app/manager/` | Manager page: requests of the team, delegations, the reject dialog, and the leave limit of the team |
| `src/app/admin/` | The admin area with its tabs (`admin-area.component.ts`) and one file for each card: HR admin users (with activating, deactivating, and unlocking accounts, changing profiles, roles, working days, and the last working day, inviting people from a file, a preview of the rollover, and entering leave), departments, days without leave, webhooks, keys for other systems, notifications that failed, the archive of the activity log, the requests HR decides about, and activity log |
| `src/app/shared/` | Leave rows and types, `app-leave-decisions` (the requests a manager or HR decides about, one or several at once), `app-overtime-decisions`, the comments of a request, `app-signed-in-devices` and `app-company-account` in the account settings, `app-list-state` (loading, failed, or empty), skeletons for loading, confirm dialog, the dialog with the files of a request, the pipe `t` for texts, date functions and pipes, `leaveStatus` pipe, `appRoleVisible` directive |

## Routes

| Path | Page | Who |
| --- | --- | --- |
| `/auth/login` | Login | Everybody |
| `/auth/register` | Register | Everybody |
| `/auth/forgot-password` | Ask for a link to set a new password | Everybody |
| `/auth/reset-password#token=` | Set a new password with the link | Everybody |
| `/dashboard` | Dashboard (default) | Signed in |
| `/team/calendar` | Team leave calendar | Signed in |
| `/employee/leave` | Own leave requests | Employee, Manager |
| `/leave/history?employeeId=` | When and why leave days changed; the id is for HR | Signed in |
| `/manager/requests` | Manager review queue | Manager |
| `/admin/users` | HR admin area: people, invitations, and departments | HRAdmin |
| `/admin/users/rules` | Leave policy, leave types, holidays, days without leave, and the rollover | HRAdmin |
| `/admin/users/reports` | Files for a spreadsheet, the activity log, and sign-ins | HRAdmin |
| `/admin/users/system` | Webhooks, keys for other systems, and notifications that failed | HRAdmin |
| `/admin/leave` | Requests of people without a manager, and all others to look at | HRAdmin |

The guard `signedIn(...roles)` sends people without a session to the login, and people with another role to the dashboard. The menu in `app.ts` and `appRoleVisible` on the dashboard show only what fits the role. This is for convenience: the API enforces authorization.

## Conventions

- Standalone components only. Do not add NgModules.
- Use `inject()` for dependencies instead of constructor injection.
- Keep shared state in signal-based stores under `core/`.
- Two components in one file must not have equal `styles`: with Angular 22.0 `ng build` then finishes the bundle but never ends. Put what they share into `styles.scss`, like `.dialog-form`.
- Colors come from the Material theme in `styles.scss` (`--mat-sys-...`). `color="warn"` does nothing in Material 3; use the class `danger` for what takes something away.
- A form that shows saved settings is disabled until they are there. Otherwise the answer replaces what somebody typed meanwhile.
- While something loads, show its shape and not a spinner: `app-list-state` does it for lists (`[columns]` for tables), `app-stat` for numbers, and `app-skeleton` for everything else. Give it the size of the real content, so that nothing jumps. `app-page-skeleton` has the shape of every page, for the moment after a reload; a new page needs a case there.
- Show a skeleton only when there is nothing to show yet. A refresh leaves the old content on the screen.
- Shadows are `--app-shadow-card`, `--app-shadow-bar`, and `--app-shadow-float` in `styles.scss`. A menu in the top bar needs the class `toolbar-menu`, so that it opens below the bar.
- Buttons stay enabled when a form is incomplete. A click then shows at every field what is missing.
- Every text a person can read goes through the pipe `t` (`{{ 'Save' | t }}`) or `I18nStore.t()`. The English text is the key; the build fails until `core/i18n.th.ts` has the Thai one. Values go in braces: `'Welcome, {name}' | t: { name }`.
- Texts of the API go through `readableDates` or `I18nStore.fromApi()`. Their Thai is in `TH_API` and `TH_API_PATTERNS`; without one they stay English.
- Show dates with `leavePeriod` or `readableDates` ("7 Jan 2027"), and times and months with `localDate`, not as the API sends them.
