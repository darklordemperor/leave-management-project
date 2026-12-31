import { Routes } from '@angular/router';
import { signedIn } from './core/signed-in.guard';

export const routes: Routes = [
  {
    path: 'auth/login',
    title: 'Sign in | Leave Management',
    loadComponent: () => import('./auth/login.component').then((m) => m.LoginComponent)
  },
  {
    path: 'auth/register',
    title: 'Create account | Leave Management',
    loadComponent: () => import('./auth/register.component').then((m) => m.RegisterComponent)
  },
  {
    path: 'dashboard',
    title: 'Dashboard | Leave Management',
    canActivate: [signedIn()],
    loadComponent: () => import('./dashboard/dashboard.component').then((m) => m.DashboardComponent)
  },
  {
    path: 'employee/leave',
    title: 'My leave | Leave Management',
    canActivate: [signedIn('Employee')],
    loadComponent: () => import('./employee/employee-leave.component').then((m) => m.EmployeeLeaveComponent)
  },
  {
    path: 'manager/requests',
    title: 'Team requests | Leave Management',
    canActivate: [signedIn('Manager')],
    loadComponent: () => import('./manager/manager-requests.component').then((m) => m.ManagerRequestsComponent)
  },
  {
    path: 'team/calendar',
    title: 'Team calendar | Leave Management',
    canActivate: [signedIn()],
    loadComponent: () => import('./team/team-calendar.component').then((m) => m.TeamCalendarComponent)
  },
  {
    path: 'admin/users',
    title: 'Users | Leave Management',
    canActivate: [signedIn('HRAdmin')],
    loadComponent: () => import('./admin/admin-users.component').then((m) => m.AdminUsersComponent)
  },
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: '**', redirectTo: 'dashboard' }
];
