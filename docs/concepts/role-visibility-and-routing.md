# Role Visibility and Routing

[README](../../README.md#project-overview) · [Guide](../concepts.md#step-1-registration-and-login) · Frontend (Angular 22)

## How does the UI adapt navigation by role while relying on the API for enforcement?

An Employee should see **My Leave**, a Manager should see **Team Requests**, and an HRAdmin should see **Admin**—without duplicating three separate navigation bars. At the same time, hiding a button in Angular is only a UX convenience, never a security boundary.

The Angular 22 app uses standalone components wired in `app.routes.ts`, a route guard `signedIn(...roles)`, a menu in `app.ts` computed from `AuthStore.role()`, and a custom structural directive `[appRoleVisible]` that picks the part of the dashboard for the role. Backend Minimal API endpoints remain the authoritative security boundary.

```mermaid
flowchart LR
    Role["AuthStore.role()\n(Signal)"] --> Effect["RoleVisibleDirective effect()"]
    Effect -->|Role in allowed list| Render["ViewContainerRef.createEmbeddedView()"]
    Effect -->|Not allowed / signed out| Clear["ViewContainerRef.clear()"]
    URL["Direct URL navigation\ne.g. /admin/users"] --> Page["signedIn guard\n(login or dashboard if not allowed)"]
    Page --> API["GET /api/admin/users"]
    API -->|Non-HRAdmin| F403["Backend returns 401 / 403"]
```

## How the project implements it

[role-visible.directive.ts · L5–31](../../frontend/src/app/shared/role-visible.directive.ts#L5-L31)

```ts
@Directive({
  selector: '[appRoleVisible]'
})
export class RoleVisibleDirective {
  private readonly templateRef = inject(TemplateRef<unknown>);
  private readonly viewContainerRef = inject(ViewContainerRef);
  private readonly authStore = inject(AuthStore);
  private hasView = false;

  readonly appRoleVisible = input.required<UserRole[]>();

  constructor() {
    effect(() => {
      const allowed = this.appRoleVisible();
      const role = this.authStore.role();
      const shouldShow = !!role && allowed.includes(role);

      if (shouldShow && !this.hasView) {
        this.viewContainerRef.createEmbeddedView(this.templateRef);
        this.hasView = true;
      } else if (!shouldShow && this.hasView) {
        this.viewContainerRef.clear();
        this.hasView = false;
      }
    });
  }
}
```

Because `RoleVisibleDirective` uses `input.required<UserRole[]>()` and a reactive `effect()`, the dashboard part appears immediately upon login and disappears immediately upon logout without manual change detection. The menu does the same with `computed()`.

[app.routes.ts · L11–20](../../frontend/src/app/app.routes.ts#L11-L20)

```ts
export const routes: Routes = [
  { path: 'auth/login', title: 'Sign in | Leave Management', component: LoginComponent },
  { path: 'auth/register', title: 'Create account | Leave Management', component: RegisterComponent },
  { path: 'dashboard', title: 'Dashboard | Leave Management', component: DashboardComponent, canActivate: [signedIn()] },
  { path: 'employee/leave', title: 'My leave | Leave Management', component: EmployeeLeaveComponent, canActivate: [signedIn('Employee', 'Manager')] },
  { path: 'manager/requests', title: 'Team requests | Leave Management', component: ManagerRequestsComponent, canActivate: [signedIn('Manager')] },
  // Its tabs are children: '', 'rules', 'reports', and 'system'
  { path: 'admin/users', loadComponent: () => import('./admin/admin-area.component').then((m) => m.AdminAreaComponent), canActivate: [signedIn('HRAdmin')] },
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: '**', redirectTo: 'dashboard' }
];
```

All six routes are eagerly imported standalone components with a wildcard fallback to `/dashboard`. `signedIn` (`core/signed-in.guard.ts`) first tries the refresh cookie when nobody is signed in, for example after a reload.

## What happens when it fails?

- **Direct URL access**: If an unauthenticated visitor types `/admin/users`, the guard tries the refresh cookie and then opens `/auth/login`. An Employee lands on `/dashboard`. Anyone who gets around the guard still receives `401` or `403 FORBIDDEN` from the backend.
- **Eager bundle loading**: Because routes are not lazy-loaded via `loadComponent`, all role screens ship in the initial bundle.

## What to check

```bash
cd frontend && npm run build
```

Expected result: Angular 22 production build succeeds cleanly with standalone components and zero NgModules.

Related · [JWT and Role Authorization](jwt-and-role-authorization.md) · [Angular Signals Stores](angular-signals-stores.md)

---

Previous · [Auth Interceptor and Refresh Sharing](auth-interceptor-and-refresh-sharing.md) · Next · [Optimistic UI and Date Filtering](optimistic-ui-and-date-filtering.md)
