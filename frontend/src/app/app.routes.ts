import { Routes } from '@angular/router';
import { AdminUsersComponent } from './admin/admin-users.component';
import { LoginComponent } from './auth/login.component';
import { RegisterComponent } from './auth/register.component';
import { DashboardComponent } from './dashboard/dashboard.component';
import { EmployeeLeaveComponent } from './employee/employee-leave.component';
import { ManagerRequestsComponent } from './manager/manager-requests.component';

export const routes: Routes = [
  { path: 'auth/login', component: LoginComponent },
  { path: 'auth/register', component: RegisterComponent },
  { path: 'dashboard', component: DashboardComponent },
  { path: 'employee/leave', component: EmployeeLeaveComponent },
  { path: 'manager/requests', component: ManagerRequestsComponent },
  { path: 'admin/users', component: AdminUsersComponent },
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: '**', redirectTo: 'dashboard' }
];
