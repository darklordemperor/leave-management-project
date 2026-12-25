import { HttpClient } from '@angular/common/http';
import { Component, inject, resource } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { AdminUser, ApiResponse, UserRole } from '../core/models';
import { ListStateComponent } from '../shared/list-state.component';
import { StatComponent } from './stat.component';

@Component({
  selector: 'app-admin-dashboard',
  imports: [RouterLink, MatButtonModule, MatCardModule, ListStateComponent, StatComponent],
  template: `
    <div class="stats">
      <app-stat icon="badge" label="employees" [value]="count('Employee')" [loading]="users.isLoading()" />
      <app-stat icon="supervisor_account" label="managers" [value]="count('Manager')" [loading]="users.isLoading()" />
    </div>
    <mat-card>
      <mat-card-header><h2 mat-card-title>User administration</h2></mat-card-header>
      <mat-card-content>
        <p>See all users, their managers, and what happened to leave requests.</p>
        <app-list-state [failed]="!!users.error()" (retry)="users.reload()" />
        <a mat-flat-button routerLink="/admin/users">Open users</a>
      </mat-card-content>
    </mat-card>
  `
})
export class AdminDashboardComponent {
  private readonly http = inject(HttpClient);
  readonly users = resource({
    loader: async () =>
      (await firstValueFrom(this.http.get<ApiResponse<AdminUser[]>>(`${API_BASE_URL}/api/admin/users`))).data ?? []
  });

  count(role: UserRole): number | null {
    return this.users.hasValue() ? this.users.value().filter((user) => user.role === role).length : null;
  }
}
