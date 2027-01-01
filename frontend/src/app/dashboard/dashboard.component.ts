import { Component, inject, OnInit } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { ActivatedRoute, Router } from '@angular/router';
import { companyErrorMessage } from '../auth/auth-error';
import { AuthStore } from '../core/auth.store';
import { I18nStore } from '../core/i18n.store';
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
export class DashboardComponent implements OnInit {
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  readonly authStore = inject(AuthStore);

  /** Connecting a company account ends here. */
  ngOnInit(): void {
    const result = this.route.snapshot.queryParamMap.get('company');
    if (result === null) {
      return;
    }

    const message = result === 'LINKED' ? 'Your company account is connected' : companyErrorMessage(result)!;
    this.snackBar.open(this.i18n.t(message), this.i18n.t('Close'), { duration: 6000 });
    // So a reload does not say it again
    void this.router.navigate([], { queryParams: {}, replaceUrl: true });
  }
}
