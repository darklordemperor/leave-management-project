import { Component, inject } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { AuthStore } from '../core/auth.store';
import { RoleVisibleDirective } from '../shared/role-visible.directive';

@Component({
  selector: 'app-dashboard',
  imports: [RouterLink, MatCardModule, RoleVisibleDirective],
  template: `
    <section class="page-grid">
      <mat-card>
        <mat-card-header><h1 mat-card-title>Welcome, {{ authStore.session()?.username }}</h1></mat-card-header>
        <mat-card-content>Role: {{ authStore.role() }}</mat-card-content>
      </mat-card>
      <mat-card *appRoleVisible="['Employee']">
        <mat-card-header><h2 mat-card-title>My leave</h2></mat-card-header>
        <mat-card-content><a routerLink="/employee/leave">Open leave requests</a></mat-card-content>
      </mat-card>
      <mat-card *appRoleVisible="['Manager']">
        <mat-card-header><h2 mat-card-title>Team approvals</h2></mat-card-header>
        <mat-card-content><a routerLink="/manager/requests">Review pending requests</a></mat-card-content>
      </mat-card>
      <mat-card *appRoleVisible="['HRAdmin']">
        <mat-card-header><h2 mat-card-title>User administration</h2></mat-card-header>
        <mat-card-content><a routerLink="/admin/users">Manage users</a></mat-card-content>
      </mat-card>
    </section>
  `
})
export class DashboardComponent {
  readonly authStore = inject(AuthStore);
}
