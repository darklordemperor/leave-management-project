import { Component, inject } from '@angular/core';
import { AuthStore } from '../core/auth.store';
import { RoleVisibleDirective } from '../shared/role-visible.directive';
import { AdminDashboardComponent } from './admin-dashboard.component';
import { EmployeeDashboardComponent } from './employee-dashboard.component';
import { ManagerDashboardComponent } from './manager-dashboard.component';
import { TranslatePipe } from '../shared/translate.pipe';

@Component({
  selector: 'app-dashboard',
  imports: [AdminDashboardComponent, EmployeeDashboardComponent, ManagerDashboardComponent, RoleVisibleDirective, TranslatePipe],
  template: `
    <section class="content-layout single">
      <h1 class="page-title">{{ 'Welcome, {name}' | t: { name: authStore.session()?.username } }}</h1>
      <app-employee-dashboard class="page-stack" *appRoleVisible="['Employee']" />
      <app-manager-dashboard class="page-stack" *appRoleVisible="['Manager']" />
      <app-admin-dashboard class="page-stack" *appRoleVisible="['HRAdmin']" />
    </section>
  `
})
export class DashboardComponent {
  readonly authStore = inject(AuthStore);
}
