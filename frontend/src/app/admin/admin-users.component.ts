import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { ActivityLog, AdminUser, ApiResponse, Invitation, LeavePolicy, LoginAttempt, Page, PublicHoliday, UserRole, YearlyRollover } from '../core/models';
import { ListStateComponent } from '../shared/list-state.component';
import { ReadableDatesPipe } from '../shared/readable-dates.pipe';
import {
  AdjustBalanceDialogComponent,
  AdjustBalanceResult,
  ReassignManagerDialogComponent,
  ReassignManagerDialogData,
  ResetPasswordDialogComponent
} from './admin-dialogs.component';

@Component({
  selector: 'app-admin-users',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatSnackBarModule,
    MatTableModule,
    ListStateComponent,
    ReadableDatesPipe
  ],
  template: `
    <section class="content-layout admin-grid">
      <mat-card>
        <mat-card-header>
          <h1 mat-card-title>Users</h1>
        </mat-card-header>
        <mat-card-content>
          <div class="inline-form">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Search username</mat-label>
              <input matInput [value]="searchQuery" (input)="onSearch($any($event.target).value)" placeholder="Type username…" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Role</mat-label>
              <mat-select [value]="roleFilter" (selectionChange)="onRoleFilter($event.value)">
                <mat-option value="">All roles</mat-option>
                <mat-option value="Employee">Employee</mat-option>
                <mat-option value="Manager">Manager</mat-option>
                <mat-option value="HRAdmin">HRAdmin</mat-option>
              </mat-select>
            </mat-form-field>
            <button mat-stroked-button (click)="downloadCsv('leave-requests.csv')">Export Leave CSV</button>
            <button mat-stroked-button (click)="downloadCsv('activity-logs.csv')">Export Activity CSV</button>
          </div>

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
              <ng-container matColumnDef="balances">
                <th mat-header-cell *matHeaderCellDef>Balances</th>
                <td mat-cell data-label="Balances" *matCellDef="let user">
                  @if (user.role === 'Employee') {
                    {{ user.annualLeaveBalance ?? '-' }} annual / {{ user.sickLeaveBalance ?? '-' }} sick
                  } @else {
                    -
                  }
                </td>
              </ng-container>
              <ng-container matColumnDef="createdAt">
                <th mat-header-cell *matHeaderCellDef>Created</th>
                <td mat-cell data-label="Created" *matCellDef="let user">{{ formatDate(user.createdAt) }}</td>
              </ng-container>
              <ng-container matColumnDef="actions">
                <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">Actions</span></th>
                <td mat-cell *matCellDef="let user">
                  <div class="row-actions">
                    @if (user.role === 'Employee') {
                      <button mat-button (click)="reassignManager(user)">Manager</button>
                      <button mat-button (click)="adjustBalance(user)">Balances</button>
                    }
                    <button mat-button class="danger" (click)="resetPassword(user)">Reset PW</button>
                  </div>
                </td>
              </ng-container>

              <tr mat-header-row *matHeaderRowDef="userColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: userColumns"></tr>
            </table>
          }
          <app-list-state [loading]="loading()" [loadingMore]="loadingMoreUsers()" [failed]="failed()" [columns]="userColumnNames" (retry)="load()" />
          @if (nextUserCursor() && !loadingMoreUsers()) {
            <button mat-button (click)="loadMoreUsers()">Load more</button>
          }
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>Yearly leave rollover</h2>
        </mat-card-header>
        <mat-card-content>
          <form class="inline-form" [formGroup]="rolloverForm" (ngSubmit)="runRollover()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Year</mat-label>
              <input matInput type="number" min="2020" max="2100" formControlName="year" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Annual entitlement</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="annualEntitlement" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Carry-over cap</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="maxCarryOverDays" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Sick entitlement</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="sickEntitlement" />
            </mat-form-field>
            <button mat-flat-button type="submit">Run rollover</button>
          </form>
          @if (rollovers().length > 0) {
            <table mat-table [dataSource]="rollovers()" class="data-table">
              <ng-container matColumnDef="year">
                <th mat-header-cell *matHeaderCellDef>Year</th>
                <td mat-cell data-label="Year" *matCellDef="let r">{{ r.year }}</td>
              </ng-container>
              <ng-container matColumnDef="employees">
                <th mat-header-cell *matHeaderCellDef>Employees</th>
                <td mat-cell data-label="Employees" *matCellDef="let r">{{ r.employeesUpdated }}</td>
              </ng-container>
              <ng-container matColumnDef="rules">
                <th mat-header-cell *matHeaderCellDef>Rules</th>
                <td mat-cell data-label="Rules" *matCellDef="let r">+{{ r.annualEntitlement }} annual (cap {{ r.maxCarryOverDays }}), {{ r.sickEntitlement }} sick</td>
              </ng-container>
              <ng-container matColumnDef="executedAt">
                <th mat-header-cell *matHeaderCellDef>Completed</th>
                <td mat-cell data-label="Completed" *matCellDef="let r">{{ formatDate(r.executedAt) }}</td>
              </ng-container>
              <tr mat-header-row *matHeaderRowDef="rolloverColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: rolloverColumns"></tr>
            </table>
          }
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>Registration invitations</h2>
        </mat-card-header>
        <mat-card-content>
          <form class="inline-form" [formGroup]="inviteForm" (ngSubmit)="createInvitation()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Role</mat-label>
              <mat-select formControlName="role">
                <mat-option value="Employee">Employee</mat-option>
                <mat-option value="Manager">Manager</mat-option>
              </mat-select>
            </mat-form-field>
            @if (inviteForm.controls.role.value === 'Employee') {
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>Manager username (optional)</mat-label>
                <input matInput formControlName="managerUsername" />
              </mat-form-field>
            }
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Expires in (days)</mat-label>
              <input matInput type="number" min="1" max="90" formControlName="expiresInDays" />
            </mat-form-field>
            <button mat-flat-button type="submit">Create invitation</button>
          </form>

          @if (invitations().length > 0) {
            <table mat-table [dataSource]="invitations()" class="data-table">
              <ng-container matColumnDef="code">
                <th mat-header-cell *matHeaderCellDef>Code</th>
                <td mat-cell data-label="Code" *matCellDef="let inv"><code>{{ inv.code }}</code></td>
              </ng-container>
              <ng-container matColumnDef="role">
                <th mat-header-cell *matHeaderCellDef>Role</th>
                <td mat-cell data-label="Role" *matCellDef="let inv">{{ inv.role }}</td>
              </ng-container>
              <ng-container matColumnDef="manager">
                <th mat-header-cell *matHeaderCellDef>Manager</th>
                <td mat-cell data-label="Manager" *matCellDef="let inv">{{ inv.managerUsername || '-' }}</td>
              </ng-container>
              <ng-container matColumnDef="status">
                <th mat-header-cell *matHeaderCellDef>Status</th>
                <td mat-cell data-label="Status" *matCellDef="let inv">{{ inv.usedAt ? 'Used' : 'Active' }}</td>
              </ng-container>
              <ng-container matColumnDef="actions">
                <th mat-header-cell *matHeaderCellDef></th>
                <td mat-cell *matCellDef="let inv">
                  @if (!inv.usedAt) {
                    <button mat-button class="danger" (click)="revokeInvitation(inv)">Revoke</button>
                  }
                </td>
              </ng-container>
              <tr mat-header-row *matHeaderRowDef="inviteColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: inviteColumns"></tr>
            </table>
          }
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>Public holidays</h2>
        </mat-card-header>
        <mat-card-content>
          <form class="inline-form" [formGroup]="holidayForm" (ngSubmit)="addHoliday()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Date</mat-label>
              <input matInput type="date" formControlName="date" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Holiday name</mat-label>
              <input matInput formControlName="name" maxlength="150" />
            </mat-form-field>
            <button mat-flat-button type="submit">Add holiday</button>
          </form>

          @if (holidays().length > 0) {
            <table mat-table [dataSource]="holidays()" class="data-table">
              <ng-container matColumnDef="date">
                <th mat-header-cell *matHeaderCellDef>Date</th>
                <td mat-cell data-label="Date" *matCellDef="let h">{{ h.date | readableDates }}</td>
              </ng-container>
              <ng-container matColumnDef="name">
                <th mat-header-cell *matHeaderCellDef>Name</th>
                <td mat-cell data-label="Name" *matCellDef="let h">{{ h.name }}</td>
              </ng-container>
              <ng-container matColumnDef="actions">
                <th mat-header-cell *matHeaderCellDef></th>
                <td mat-cell *matCellDef="let h">
                  <button mat-button class="danger" (click)="deleteHoliday(h)">Remove</button>
                </td>
              </ng-container>
              <tr mat-header-row *matHeaderRowDef="holidayColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: holidayColumns"></tr>
            </table>
          }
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

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>Leave policy</h2>
        </mat-card-header>
        <mat-card-content>
          <form class="inline-form" [formGroup]="policyForm" (ngSubmit)="savePolicy()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Default annual days</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="defaultAnnualDays" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Default sick days</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="defaultSickDays" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Annual min notice (days)</mat-label>
              <input matInput type="number" min="0" max="365" formControlName="annualMinNoticeDays" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Sick attachment threshold (days)</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="sickAttachmentThresholdDays" />
            </mat-form-field>
            <button mat-flat-button type="submit">Save policy</button>
          </form>
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>Login audit history</h2>
        </mat-card-header>
        <mat-card-content>
          @if (loginHistory().length > 0) {
            <table mat-table [dataSource]="loginHistory()" class="data-table">
              <ng-container matColumnDef="createdAt">
                <th mat-header-cell *matHeaderCellDef>Date</th>
                <td mat-cell data-label="Date" *matCellDef="let item">{{ formatDate(item.createdAt) }}</td>
              </ng-container>
              <ng-container matColumnDef="username">
                <th mat-header-cell *matHeaderCellDef>Username</th>
                <td mat-cell data-label="Username" *matCellDef="let item">{{ item.username }}</td>
              </ng-container>
              <ng-container matColumnDef="result">
                <th mat-header-cell *matHeaderCellDef>Result</th>
                <td mat-cell data-label="Result" *matCellDef="let item">{{ item.succeeded ? 'Succeeded' : (item.failureReason || 'Failed') }}</td>
              </ng-container>
              <ng-container matColumnDef="ip">
                <th mat-header-cell *matHeaderCellDef>IP</th>
                <td mat-cell data-label="IP" *matCellDef="let item">{{ item.ipAddress || '-' }}</td>
              </ng-container>
              <tr mat-header-row *matHeaderRowDef="loginColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: loginColumns"></tr>
            </table>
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

    .inline-form {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
      margin-bottom: 16px;
    }
  `]
})
export class AdminUsersComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);

  readonly loading = signal(true);
  readonly loadingMoreUsers = signal(false);
  readonly loadingMore = signal(false);
  readonly failed = signal(false);
  readonly users = signal<AdminUser[]>([]);
  readonly managers = signal<AdminUser[]>([]);
  readonly nextUserCursor = signal<string | null>(null);
  readonly rollovers = signal<YearlyRollover[]>([]);
  readonly invitations = signal<Invitation[]>([]);
  readonly holidays = signal<PublicHoliday[]>([]);
  readonly activityLogs = signal<ActivityLog[]>([]);
  readonly nextActivityCursor = signal<string | null>(null);
  readonly loginHistory = signal<LoginAttempt[]>([]);

  searchQuery = '';
  roleFilter: UserRole | '' = '';

  readonly userColumns = ['username', 'role', 'name', 'department', 'manager', 'balances', 'createdAt', 'actions'];
  readonly userColumnNames = ['Username', 'Role', 'Name', 'Department', 'Manager', 'Balances', 'Created', ''];
  readonly rolloverColumns = ['year', 'employees', 'rules', 'executedAt'];
  readonly inviteColumns = ['code', 'role', 'manager', 'status', 'actions'];
  readonly holidayColumns = ['date', 'name', 'actions'];
  readonly activityColumns = ['createdAt', 'actor', 'action', 'message'];
  readonly activityColumnNames = ['Date', 'User', 'Action', 'Details'];
  readonly loginColumns = ['createdAt', 'username', 'result', 'ip'];

  readonly policyForm = this.fb.nonNullable.group({
    defaultAnnualDays: [10, [Validators.required, Validators.min(0)]],
    defaultSickDays: [5, [Validators.required, Validators.min(0)]],
    annualMinNoticeDays: [0, [Validators.required, Validators.min(0), Validators.max(365)]],
    sickAttachmentThresholdDays: [0, [Validators.required, Validators.min(0)]]
  });

  readonly rolloverForm = this.fb.nonNullable.group({
    year: [new Date().getFullYear() + 1, [Validators.required, Validators.min(2020), Validators.max(2100)]],
    annualEntitlement: [10, [Validators.required, Validators.min(0)]],
    maxCarryOverDays: [5, [Validators.required, Validators.min(0)]],
    sickEntitlement: [5, [Validators.required, Validators.min(0)]]
  });

  readonly inviteForm = this.fb.nonNullable.group({
    role: ['Employee' as 'Employee' | 'Manager', Validators.required],
    managerUsername: [''],
    expiresInDays: [7, [Validators.required, Validators.min(1), Validators.max(90)]]
  });

  readonly holidayForm = this.fb.nonNullable.group({
    date: ['', Validators.required],
    name: ['', Validators.required]
  });

  ngOnInit(): void {
    void this.load();
  }

  onSearch(query: string): void {
    this.searchQuery = query;
    void this.reloadUsers();
  }

  onRoleFilter(role: UserRole | ''): void {
    this.roleFilter = role;
    void this.reloadUsers();
  }

  async reloadUsers(): Promise<void> {
    const params: Record<string, string> = {};
    if (this.searchQuery.trim()) {
      params['q'] = this.searchQuery.trim();
    }
    if (this.roleFilter) {
      params['role'] = this.roleFilter;
    }

    const page = await this.fetchUsers(params);
    this.users.set(page?.items ?? []);
    this.nextUserCursor.set(page?.nextCursor ?? null);
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.failed.set(false);
    try {
      const [usersPage, managersPage, activity, invitesPage, holidays, rollovers, policyRes, loginRes] = await Promise.all([
        this.fetchUsers({}),
        this.fetchUsers({ role: 'Manager', limit: '100' }),
        this.fetchActivity({}),
        firstValueFrom(this.http.get<ApiResponse<Page<Invitation>>>(`${API_BASE_URL}/api/admin/invitations`)),
        firstValueFrom(this.http.get<ApiResponse<PublicHoliday[]>>(`${API_BASE_URL}/api/public-holidays`)),
        firstValueFrom(this.http.get<ApiResponse<YearlyRollover[]>>(`${API_BASE_URL}/api/admin/rollovers`)),
        firstValueFrom(this.http.get<ApiResponse<LeavePolicy>>(`${API_BASE_URL}/api/leave-policy`)),
        firstValueFrom(this.http.get<ApiResponse<Page<LoginAttempt>>>(`${API_BASE_URL}/api/admin/login-history`))
      ]);

      this.users.set(usersPage?.items ?? []);
      this.managers.set(managersPage?.items ?? []);
      this.nextUserCursor.set(usersPage?.nextCursor ?? null);
      this.activityLogs.set(activity?.items ?? []);
      this.nextActivityCursor.set(activity?.nextCursor ?? null);
      this.invitations.set(invitesPage.data?.items ?? []);
      this.holidays.set(holidays.data ?? []);
      this.rollovers.set(rollovers.data ?? []);
      this.loginHistory.set(loginRes.data?.items ?? []);
      if (policyRes.data) {
        this.policyForm.patchValue({
          defaultAnnualDays: policyRes.data.defaultAnnualDays,
          defaultSickDays: policyRes.data.defaultSickDays,
          annualMinNoticeDays: policyRes.data.annualMinNoticeDays,
          sickAttachmentThresholdDays: policyRes.data.sickAttachmentThresholdDays
        });
      }
    } catch {
      this.failed.set(true);
    } finally {
      this.loading.set(false);
    }
  }

  async loadMoreUsers(): Promise<void> {
    const cursor = this.nextUserCursor();
    if (!cursor) {
      return;
    }

    this.loadingMoreUsers.set(true);
    try {
      const params: Record<string, string> = { cursor };
      if (this.searchQuery.trim()) {
        params['q'] = this.searchQuery.trim();
      }
      if (this.roleFilter) {
        params['role'] = this.roleFilter;
      }
      const page = await this.fetchUsers(params);
      if (this.nextUserCursor() === cursor) {
        this.users.update((list) => [...list, ...(page?.items ?? [])]);
        this.nextUserCursor.set(page?.nextCursor ?? null);
      }
    } finally {
      this.loadingMoreUsers.set(false);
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

  async downloadCsv(file: 'leave-requests.csv' | 'activity-logs.csv'): Promise<void> {
    try {
      const blob = await firstValueFrom(
        this.http.get(`${API_BASE_URL}/api/admin/reports/${file}`, { responseType: 'blob' })
      );
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = file;
      a.click();
      URL.revokeObjectURL(url);
    } catch {
      this.snackBar.open(`Failed to export ${file}`, 'Close', { duration: 3000 });
    }
  }

  async savePolicy(): Promise<void> {
    if (this.policyForm.invalid) {
      return;
    }

    try {
      await firstValueFrom(this.http.put(`${API_BASE_URL}/api/leave-policy`, this.policyForm.getRawValue()));
      this.snackBar.open('Leave policy saved', 'Close', { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to save policy'), 'Close', { duration: 3000 });
    }
  }

  async runRollover(): Promise<void> {
    if (this.rolloverForm.invalid) {
      return;
    }

    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<YearlyRollover>>(`${API_BASE_URL}/api/admin/rollover`, this.rolloverForm.getRawValue())
      );
      if (res.data) {
        this.snackBar.open(`Rollover for ${res.data.year} updated ${res.data.employeesUpdated} employees`, 'Close', { duration: 3500 });
        await this.load();
      }
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Rollover failed'), 'Close', { duration: 3000 });
    }
  }

  async createInvitation(): Promise<void> {
    if (this.inviteForm.invalid) {
      return;
    }

    const { role, managerUsername, expiresInDays } = this.inviteForm.getRawValue();
    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<Invitation>>(`${API_BASE_URL}/api/admin/invitations`, {
          role,
          managerUsername: role === 'Employee' && managerUsername.trim() ? managerUsername.trim() : null,
          expiresInDays
        })
      );
      if (res.data) {
        this.invitations.update((list) => [res.data!, ...list]);
        this.snackBar.open(`Invitation created: ${res.data.code}`, 'Close', { duration: 4000 });
      }
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to create invitation'), 'Close', { duration: 3000 });
    }
  }

  async revokeInvitation(inv: Invitation): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/admin/invitations/${inv.id}`));
      this.invitations.update((list) => list.filter((i) => i.id !== inv.id));
      this.snackBar.open('Invitation revoked', 'Close', { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to revoke invitation'), 'Close', { duration: 3000 });
    }
  }

  async addHoliday(): Promise<void> {
    if (this.holidayForm.invalid) {
      return;
    }

    const { date, name } = this.holidayForm.getRawValue();
    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<PublicHoliday>>(`${API_BASE_URL}/api/public-holidays`, { date, name: name.trim() })
      );
      if (res.data) {
        this.holidays.update((list) => [...list, res.data!].sort((a, b) => a.date.localeCompare(b.date)));
        this.holidayForm.reset({ date: '', name: '' });
        this.snackBar.open('Public holiday added', 'Close', { duration: 2500 });
      }
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to add public holiday'), 'Close', { duration: 3000 });
    }
  }

  async deleteHoliday(holiday: PublicHoliday): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/public-holidays/${holiday.id}`));
      this.holidays.update((list) => list.filter((h) => h.id !== holiday.id));
      this.snackBar.open('Public holiday removed', 'Close', { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to remove public holiday'), 'Close', { duration: 3000 });
    }
  }

  async reassignManager(user: AdminUser): Promise<void> {
    const result = await firstValueFrom(
      this.dialog.open<ReassignManagerDialogComponent, ReassignManagerDialogData, string | null>(
        ReassignManagerDialogComponent,
        { data: { user, managers: this.managers() }, width: '400px' }
      ).afterClosed()
    );
    if (result === undefined) {
      return;
    }

    try {
      await firstValueFrom(
        this.http.patch(`${API_BASE_URL}/api/admin/users/${user.id}/manager`, {
          managerUsername: result || null
        })
      );
      this.snackBar.open('Manager updated', 'Close', { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to update manager'), 'Close', { duration: 3000 });
    }
  }

  async adjustBalance(user: AdminUser): Promise<void> {
    const result = await firstValueFrom(
      this.dialog.open<AdjustBalanceDialogComponent, AdminUser, AdjustBalanceResult>(
        AdjustBalanceDialogComponent,
        { data: user, width: '400px' }
      ).afterClosed()
    );
    if (!result) {
      return;
    }

    try {
      await firstValueFrom(
        this.http.patch(`${API_BASE_URL}/api/admin/users/${user.id}/balance`, result)
      );
      this.snackBar.open('Leave balances updated', 'Close', { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to update balances'), 'Close', { duration: 3000 });
    }
  }

  async resetPassword(user: AdminUser): Promise<void> {
    const newPassword = await firstValueFrom(
      this.dialog.open<ResetPasswordDialogComponent, AdminUser, string>(
        ResetPasswordDialogComponent,
        { data: user, width: '400px' }
      ).afterClosed()
    );
    if (!newPassword) {
      return;
    }

    try {
      await firstValueFrom(
        this.http.post(`${API_BASE_URL}/api/admin/users/${user.id}/reset-password`, { newPassword })
      );
      this.snackBar.open(`Password reset for ${user.username}`, 'Close', { duration: 3000 });
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to reset password'), 'Close', { duration: 3000 });
    }
  }

  private async fetchUsers(params: Record<string, string>): Promise<Page<AdminUser> | null> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<Page<AdminUser>>>(`${API_BASE_URL}/api/admin/users`, { params })
    );
    return response.data;
  }

  private async fetchActivity(params: Record<string, string>): Promise<Page<ActivityLog> | null> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<Page<ActivityLog>>>(`${API_BASE_URL}/api/admin/activity-logs`, { params })
    );
    return response.data;
  }

  private errorMessage(error: unknown, fallback: string): string {
    return error instanceof HttpErrorResponse && error.error?.message ? error.error.message : fallback;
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
    return action.replace(/([a-z])([A-Z])/g, '$1 $2');
  }
}
