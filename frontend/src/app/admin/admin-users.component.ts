import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { ActivityLog, AdminUser, ApiResponse } from '../core/models';

@Component({
  selector: 'app-admin-users',
  imports: [MatCardModule, MatTableModule],
  template: `
    <section class="content-layout admin-grid">
      <mat-card>
        <mat-card-header>
          <mat-card-title>Users</mat-card-title>
        </mat-card-header>
        <mat-card-content>
          <table mat-table [dataSource]="users()" class="admin-table">
            <ng-container matColumnDef="username">
              <th mat-header-cell *matHeaderCellDef>Username</th>
              <td mat-cell *matCellDef="let user">{{ user.username }}</td>
            </ng-container>
            <ng-container matColumnDef="role">
              <th mat-header-cell *matHeaderCellDef>Role</th>
              <td mat-cell *matCellDef="let user">{{ user.role }}</td>
            </ng-container>
            <ng-container matColumnDef="name">
              <th mat-header-cell *matHeaderCellDef>Name</th>
              <td mat-cell *matCellDef="let user">{{ fullName(user) }}</td>
            </ng-container>
            <ng-container matColumnDef="department">
              <th mat-header-cell *matHeaderCellDef>Department</th>
              <td mat-cell *matCellDef="let user">{{ user.department || '-' }}</td>
            </ng-container>
            <ng-container matColumnDef="manager">
              <th mat-header-cell *matHeaderCellDef>Manager</th>
              <td mat-cell *matCellDef="let user">{{ user.managerUsername || '-' }}</td>
            </ng-container>
            <ng-container matColumnDef="createdAt">
              <th mat-header-cell *matHeaderCellDef>Created</th>
              <td mat-cell *matCellDef="let user">{{ formatDate(user.createdAt) }}</td>
            </ng-container>

            <tr mat-header-row *matHeaderRowDef="userColumns"></tr>
            <tr mat-row *matRowDef="let row; columns: userColumns"></tr>
          </table>
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-header>
          <mat-card-title>Activity log</mat-card-title>
        </mat-card-header>
        <mat-card-content>
          <table mat-table [dataSource]="activityLogs()" class="admin-table">
            <ng-container matColumnDef="createdAt">
              <th mat-header-cell *matHeaderCellDef>Date</th>
              <td mat-cell *matCellDef="let log">{{ formatDate(log.createdAt) }}</td>
            </ng-container>
            <ng-container matColumnDef="actor">
              <th mat-header-cell *matHeaderCellDef>User</th>
              <td mat-cell *matCellDef="let log">{{ log.actorUsername }}</td>
            </ng-container>
            <ng-container matColumnDef="action">
              <th mat-header-cell *matHeaderCellDef>Action</th>
              <td mat-cell *matCellDef="let log">{{ actionLabel(log.action) }}</td>
            </ng-container>
            <ng-container matColumnDef="message">
              <th mat-header-cell *matHeaderCellDef>Details</th>
              <td mat-cell *matCellDef="let log">{{ log.message }}</td>
            </ng-container>

            <tr mat-header-row *matHeaderRowDef="activityColumns"></tr>
            <tr mat-row *matRowDef="let row; columns: activityColumns"></tr>
          </table>
        </mat-card-content>
      </mat-card>
    </section>
  `,
  styles: [`
    .admin-grid {
      display: grid;
      grid-template-columns: 1fr;
      gap: 24px;
    }

    .admin-table {
      width: 100%;
    }
  `]
})
export class AdminUsersComponent implements OnInit {
  private readonly http = inject(HttpClient);

  readonly users = signal<AdminUser[]>([]);
  readonly activityLogs = signal<ActivityLog[]>([]);
  readonly userColumns = ['username', 'role', 'name', 'department', 'manager', 'createdAt'];
  readonly activityColumns = ['createdAt', 'actor', 'action', 'message'];

  async ngOnInit(): Promise<void> {
    const [users, activityLogs] = await Promise.all([
      firstValueFrom(this.http.get<ApiResponse<AdminUser[]>>(`${API_BASE_URL}/api/admin/users`)),
      firstValueFrom(this.http.get<ApiResponse<ActivityLog[]>>(`${API_BASE_URL}/api/admin/activity-logs`))
    ]);

    this.users.set(users.data ?? []);
    this.activityLogs.set(activityLogs.data ?? []);
  }

  fullName(user: AdminUser): string {
    return [user.firstName, user.lastName].filter(Boolean).join(' ') || '-';
  }

  formatDate(value: string): string {
    return new Intl.DateTimeFormat(undefined, {
      dateStyle: 'medium',
      timeStyle: 'short'
    }).format(new Date(value));
  }

  actionLabel(action: ActivityLog['action']): string {
    return action.replace('Leave', 'Leave ');
  }
}
