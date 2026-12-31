import { HttpClient } from '@angular/common/http';
import { Component, inject, resource } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { AdminUser, AnalyticsSummary, ApiResponse, Page, UserRole } from '../core/models';
import { ListStateComponent } from '../shared/list-state.component';
import { StatComponent } from './stat.component';
import { TranslatePipe } from '../shared/translate.pipe';

@Component({
  selector: 'app-admin-dashboard',
  imports: [RouterLink, MatButtonModule, MatCardModule, ListStateComponent, StatComponent, TranslatePipe],
  template: `
    <div class="stats">
      <app-stat icon="badge" [label]="'employees' | t" [value]="count('Employee')" [loading]="users.isLoading()" />
      <app-stat icon="supervisor_account" [label]="'managers' | t" [value]="count('Manager')" [loading]="users.isLoading()" />
      @if (analytics.hasValue() && analytics.value(); as summary) {
        <app-stat icon="check_circle" [label]="'approved this year' | t" [value]="summary.approvedRequests" [loading]="false" />
        <app-stat icon="schedule" [label]="'avg approval hours' | t" [value]="summary.averageApprovalHours" [loading]="false" />
      }
    </div>
    <mat-card>
      <mat-card-header><h2 mat-card-title>{{ 'User administration' | t }}</h2></mat-card-header>
      <mat-card-content>
        <p>{{ 'See all users, their managers, policies, rollovers, and what happened to leave requests.' | t }}</p>
        <app-list-state [failed]="!!users.error()" (retry)="users.reload()" />
        <a mat-flat-button routerLink="/admin/users">{{ 'Open users' | t }}</a>
      </mat-card-content>
    </mat-card>
    @if (analytics.hasValue() && analytics.value(); as summary) {
      @if (summary.byDepartment.length > 0) {
        <mat-card>
          <mat-card-header><h2 mat-card-title>{{ 'Leave days by department ({year})' | t: { year: summary.year } }}</h2></mat-card-header>
          <mat-card-content>
            @for (dept of summary.byDepartment; track dept.department) {
              <div class="bar-row">
                <span>{{ dept.department }}</span>
                <strong>{{ '{days} days ({requests} requests)' | t: { days: dept.totalDays, requests: dept.requests } }}</strong>
              </div>
            }
          </mat-card-content>
        </mat-card>
      }
    }
  `,
  styles: `
    .bar-row {
      display: flex;
      justify-content: space-between;
      padding: 6px 0;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }
  `
})
export class AdminDashboardComponent {
  private readonly http = inject(HttpClient);
  readonly users = resource({
    loader: async () =>
      (await firstValueFrom(this.http.get<ApiResponse<Page<AdminUser>>>(`${API_BASE_URL}/api/admin/users`, { params: { limit: '100' } }))).data?.items ?? []
  });
  readonly analytics = resource({
    loader: async () =>
      firstValueFrom(this.http.get<ApiResponse<AnalyticsSummary>>(`${API_BASE_URL}/api/admin/analytics/summary`))
        .then((res) => res.data)
        .catch(() => null)
  });

  count(role: UserRole): number | null {
    return this.users.hasValue() ? this.users.value().filter((user) => user.role === role).length : null;
  }
}
