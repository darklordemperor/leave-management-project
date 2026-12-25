import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { ActivityLog, AdminUser, ApiResponse, Page } from '../core/models';
import { ListStateComponent } from '../shared/list-state.component';
import { ReadableDatesPipe } from '../shared/readable-dates.pipe';

@Component({
  selector: 'app-admin-users',
  imports: [MatButtonModule, MatCardModule, MatTableModule, ListStateComponent, ReadableDatesPipe],
  template: `
    <section class="content-layout admin-grid">
      <mat-card>
        <mat-card-header>
          <h1 mat-card-title>Users</h1>
        </mat-card-header>
        <mat-card-content>
          @if (users().length > 0) {
            <table mat-table [dataSource]="users()" class="data-table">
              <ng-container matColumnDef="username">
                <th mat-header-cell *matHeaderCellDef>Username</th>
                <td mat-cell data-label="Username" *matCellDef="let user">{{ user.username }}</td>
              </ng-container>
              <ng-container matColumnDef="role">
                <th mat-header-cell *matHeaderCellDef>Role</th>
                <td mat-cell data-label="Role" *matCellDef="let user">{{ user.role }}</td>
              </ng-container>
              <ng-container matColumnDef="name">
                <th mat-header-cell *matHeaderCellDef>Name</th>
                <td mat-cell data-label="Name" *matCellDef="let user">{{ fullName(user) }}</td>
              </ng-container>
              <ng-container matColumnDef="department">
                <th mat-header-cell *matHeaderCellDef>Department</th>
                <td mat-cell data-label="Department" *matCellDef="let user">{{ user.department || '-' }}</td>
              </ng-container>
              <ng-container matColumnDef="manager">
                <th mat-header-cell *matHeaderCellDef>Manager</th>
                <td mat-cell data-label="Manager" *matCellDef="let user">{{ user.managerUsername || '-' }}</td>
              </ng-container>
              <ng-container matColumnDef="createdAt">
                <th mat-header-cell *matHeaderCellDef>Created</th>
                <td mat-cell data-label="Created" *matCellDef="let user">{{ formatDate(user.createdAt) }}</td>
              </ng-container>

              <tr mat-header-row *matHeaderRowDef="userColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: userColumns"></tr>
            </table>
          }
          <app-list-state [loading]="loading()" [failed]="failed()" [columns]="userColumnNames" (retry)="load()" />
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>Activity log</h2>
        </mat-card-header>
        <mat-card-content>
          @if (activityLogs().length > 0) {
            <table mat-table [dataSource]="activityLogs()" class="data-table">
              <ng-container matColumnDef="createdAt">
                <th mat-header-cell *matHeaderCellDef>Date</th>
                <td mat-cell data-label="Date" *matCellDef="let log">{{ formatDate(log.createdAt) }}</td>
              </ng-container>
              <ng-container matColumnDef="actor">
                <th mat-header-cell *matHeaderCellDef>User</th>
                <td mat-cell data-label="User" *matCellDef="let log">{{ log.actorUsername }}</td>
              </ng-container>
              <ng-container matColumnDef="action">
                <th mat-header-cell *matHeaderCellDef>Action</th>
                <td mat-cell data-label="Action" *matCellDef="let log">{{ actionLabel(log.action) }}</td>
              </ng-container>
              <ng-container matColumnDef="message">
                <th mat-header-cell *matHeaderCellDef>Details</th>
                <td mat-cell data-label="Details" *matCellDef="let log">{{ log.message | readableDates }}</td>
              </ng-container>

              <tr mat-header-row *matHeaderRowDef="activityColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: activityColumns"></tr>
            </table>
          }
          <app-list-state
            [loading]="loading()"
            [loadingMore]="loadingMore()"
            [columns]="activityColumnNames"
            [failed]="failed()"
            [empty]="activityLogs().length === 0"
            icon="history"
            text="Nothing has happened yet."
            (retry)="load()" />
          @if (nextActivityCursor() && !loadingMore()) {
            <button mat-button (click)="loadMoreActivity()">Load more</button>
          }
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
  `]
})
export class AdminUsersComponent implements OnInit {
  private readonly http = inject(HttpClient);

  readonly loading = signal(true);
  readonly loadingMore = signal(false);
  readonly failed = signal(false);
  readonly users = signal<AdminUser[]>([]);
  readonly activityLogs = signal<ActivityLog[]>([]);
  readonly nextActivityCursor = signal<string | null>(null);
  readonly userColumns = ['username', 'role', 'name', 'department', 'manager', 'createdAt'];
  readonly userColumnNames = ['Username', 'Role', 'Name', 'Department', 'Manager', 'Created'];
  readonly activityColumns = ['createdAt', 'actor', 'action', 'message'];
  readonly activityColumnNames = ['Date', 'User', 'Action', 'Details'];

  ngOnInit(): void {
    void this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.failed.set(false);
    try {
      const [users, activity] = await Promise.all([
        firstValueFrom(this.http.get<ApiResponse<AdminUser[]>>(`${API_BASE_URL}/api/admin/users`)),
        this.fetchActivity({})
      ]);

      this.users.set(users.data ?? []);
      this.activityLogs.set(activity?.items ?? []);
      this.nextActivityCursor.set(activity?.nextCursor ?? null);
    } catch {
      this.failed.set(true);
    } finally {
      this.loading.set(false);
    }
  }

  async loadMoreActivity(): Promise<void> {
    const cursor = this.nextActivityCursor();
    if (!cursor) {
      return;
    }

    this.loadingMore.set(true);
    try {
      const activity = await this.fetchActivity({ cursor });
      if (this.nextActivityCursor() === cursor) {
        this.activityLogs.update((logs) => [...logs, ...(activity?.items ?? [])]);
        this.nextActivityCursor.set(activity?.nextCursor ?? null);
      }
    } finally {
      this.loadingMore.set(false);
    }
  }

  private async fetchActivity(params: Record<string, string>): Promise<Page<ActivityLog> | null> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<Page<ActivityLog>>>(`${API_BASE_URL}/api/admin/activity-logs`, { params })
    );
    return response.data;
  }

  fullName(user: AdminUser): string {
    return [user.firstName, user.lastName].filter(Boolean).join(' ') || '-';
  }

  formatDate(value: string): string {
    return new Intl.DateTimeFormat('en-GB', {
      dateStyle: 'medium',
      timeStyle: 'short'
    }).format(new Date(value));
  }

  actionLabel(action: ActivityLog['action']): string {
    return action.replace('Leave', 'Leave ');
  }
}
