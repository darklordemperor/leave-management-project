import { Routes } from '@angular/router';
import { AdminUsersComponent } from './admin/admin-users.component';
import { LoginComponent } from './auth/login.component';
import { RegisterComponent } from './auth/register.component';
import { signedIn } from './core/signed-in.guard';
import { DashboardComponent } from './dashboard/dashboard.component';
import { EmployeeLeaveComponent } from './employee/employee-leave.component';
import { ManagerRequestsComponent } from './manager/manager-requests.component';

export const routes: Routes = [
  { path: 'auth/login', title: 'Sign in | Leave Management', component: LoginComponent },
  { path: 'auth/register', title: 'Create account | Leave Management', component: RegisterComponent },
  { path: 'dashboard', title: 'Dashboard | Leave Management', component: DashboardComponent, canActivate: [signedIn()] },
  { path: 'employee/leave', title: 'My leave | Leave Management', component: EmployeeLeaveComponent, canActivate: [signedIn('Employee')] },
  { path: 'manager/requests', title: 'Team requests | Leave Management', component: ManagerRequestsComponent, canActivate: [signedIn('Manager')] },
  { path: 'admin/users', title: 'Users | Leave Management', component: AdminUsersComponent, canActivate: [signedIn('HRAdmin')] },
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: '**', redirectTo: 'dashboard' }
];
