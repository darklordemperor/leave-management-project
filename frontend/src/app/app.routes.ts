import { Routes } from '@angular/router';
import { Text } from './core/i18n.store';
import { signedIn } from './core/signed-in.guard';

export const routes: Routes = [
  {
    path: 'auth/login',
    title: 'Sign in' satisfies Text,
    loadComponent: () => import('./auth/login.component').then((m) => m.LoginComponent)
  },
  {
    path: 'auth/register',
    title: 'Create account' satisfies Text,
    loadComponent: () => import('./auth/register.component').then((m) => m.RegisterComponent)
  },
  {
    path: 'auth/forgot-password',
    title: 'Forgot password' satisfies Text,
    loadComponent: () => import('./auth/forgot-password.component').then((m) => m.ForgotPasswordComponent)
  },
  {
    path: 'auth/reset-password',
    title: 'Choose a new password' satisfies Text,
    loadComponent: () => import('./auth/reset-password.component').then((m) => m.ResetPasswordComponent)
  },
  {
    path: 'dashboard',
    title: 'Dashboard' satisfies Text,
    canActivate: [signedIn()],
    loadComponent: () => import('./dashboard/dashboard.component').then((m) => m.DashboardComponent)
  },
  {
    path: 'employee/leave',
    title: 'My leave' satisfies Text,
    canActivate: [signedIn('Employee', 'Manager')],
    loadComponent: () => import('./employee/employee-leave.component').then((m) => m.EmployeeLeaveComponent)
  },
  {
    path: 'leave/history',
    title: 'Leave balance history' satisfies Text,
    canActivate: [signedIn()],
    loadComponent: () => import('./employee/balance-history.component').then((m) => m.BalanceHistoryComponent)
  },
  {
    path: 'manager/requests',
    title: 'Team requests' satisfies Text,
    canActivate: [signedIn('Manager')],
    loadComponent: () => import('./manager/manager-requests.component').then((m) => m.ManagerRequestsComponent)
  },
  {
    path: 'team/calendar',
    title: 'Team calendar' satisfies Text,
    canActivate: [signedIn()],
    loadComponent: () => import('./team/team-calendar.component').then((m) => m.TeamCalendarComponent)
  },
  {
    path: 'admin/users',
    canActivate: [signedIn('HRAdmin')],
    loadComponent: () => import('./admin/admin-area.component').then((m) => m.AdminAreaComponent),
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'People' satisfies Text,
        loadComponent: () => import('./admin/admin-users.component').then((m) => m.AdminUsersComponent)
      },
      {
        path: 'rules',
        title: 'Rules' satisfies Text,
        loadComponent: () => import('./admin/admin-rules.component').then((m) => m.AdminRulesComponent)
      },
      {
        path: 'reports',
        title: 'Reports' satisfies Text,
        loadComponent: () => import('./admin/admin-reports.component').then((m) => m.AdminReportsComponent)
      },
      {
        path: 'system',
        title: 'System' satisfies Text,
        loadComponent: () => import('./admin/admin-system.component').then((m) => m.AdminSystemComponent)
      }
    ]
  },
  {
    path: 'admin/leave',
    title: 'Leave requests' satisfies Text,
    canActivate: [signedIn('HRAdmin')],
    loadComponent: () => import('./admin/admin-leave.component').then((m) => m.AdminLeaveComponent)
  },
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: '**', redirectTo: 'dashboard' }
];
