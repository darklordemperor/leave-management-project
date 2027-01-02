import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatMenuModule } from '@angular/material/menu';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { DepartmentStore } from '../core/department.store';
import { LeaveTypeStore } from '../core/leave-type.store';
import { AuthStore } from '../core/auth.store';
import { I18nStore } from '../core/i18n.store';
import {
  AdminUser,
  ApiResponse,
  LastWorkingDayResult,
  Page,
  UserRole
} from '../core/models';
import { ListStateComponent } from '../shared/list-state.component';
import { LocalDatePipe } from '../shared/local-date.pipe';
import { ReadableDatesPipe } from '../shared/readable-dates.pipe';
import {
  AdjustBalanceDialogComponent,
  AdjustBalanceResult,
  DeactivateUserDialogComponent,
  EditProfileDialogComponent,
  EditProfileResult,
  ReassignManagerDialogComponent,
  ReassignManagerDialogData,
  ResetPasswordDialogComponent
} from './admin-dialogs.component';
import {
  ChangeRoleDialogComponent,
  ChangeRoleResult,
  LastWorkingDayDialogComponent,
  LastWorkingDayDialogResult,
  WorkingDaysDialogComponent
} from './people-dialogs.component';
import { EditLeaveData, EditLeaveDialogComponent, EditLeaveResult } from '../employee/edit-leave-dialog.component';
import { InvitationsComponent } from './invitations.component';
import { DepartmentsComponent } from './departments.component';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { ConfirmDialogComponent, ConfirmDialogData } from '../shared/confirm-dialog.component';
import { TranslatePipe } from '../shared/translate.pipe';

@Component({
  selector: 'app-admin-users',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatMenuModule,
    MatSelectModule,
    MatSnackBarModule,
    MatTableModule,
    DepartmentsComponent,
    InvitationsComponent,
    LocalDatePipe,
    LeaveTypeNamePipe,
    ListStateComponent,
    ReadableDatesPipe,
    TranslatePipe
  ],
  template: `
    <section class="content-layout admin-grid">
      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>{{ 'Users' | t }}</h2>
        </mat-card-header>
        <mat-card-content>
          <div class="inline-form">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Search username' | t }}</mat-label>
              <input matInput [value]="searchQuery" (input)="onSearch($any($event.target).value)" [placeholder]="'Type username…' | t" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Role' | t }}</mat-label>
              <mat-select [value]="roleFilter" (selectionChange)="onRoleFilter($event.value)">
                <mat-option value="">{{ 'All roles' | t }}</mat-option>
                <mat-option value="Employee">{{ 'Employee' | t }}</mat-option>
                <mat-option value="Manager">{{ 'Manager' | t }}</mat-option>
                <mat-option value="HRAdmin">{{ 'HRAdmin' | t }}</mat-option>
              </mat-select>
            </mat-form-field>
          </div>

          @if (users().length > 0) {
            <table mat-table [dataSource]="users()" class="data-table">
              <ng-container matColumnDef="username">
                <th mat-header-cell *matHeaderCellDef>{{ 'Username' | t }}</th>
                <td mat-cell [attr.data-label]="'Username' | t" *matCellDef="let user">
                  {{ user.username }}
                  @if (user.isActive === false) {
                    <span class="badge-muted">({{ 'Deactivated' | t }})</span>
                  }
                  @if (user.isLockedOut) {
                    <span class="badge-warn">({{ 'Locked' | t }})</span>
                  }
                  @if (user.lastWorkingDay) {
                    <br /><span class="muted">{{ 'Last working day: {date}' | t: { date: (user.lastWorkingDay | readableDates) } }}</span>
                    @if (user.annualDaysTooMany) {
                      <br /><span class="badge-warn">{{ 'Annual days used too many: {count}' | t: { count: user.annualDaysTooMany } }}</span>
                    }
                  }
                </td>
              </ng-container>
              <ng-container matColumnDef="role">
                <th mat-header-cell *matHeaderCellDef>{{ 'Role' | t }}</th>
                <td mat-cell [attr.data-label]="'Role' | t" *matCellDef="let user">{{ user.role | t }}</td>
              </ng-container>
              <ng-container matColumnDef="name">
                <th mat-header-cell *matHeaderCellDef>{{ 'Name' | t }}</th>
                <td mat-cell [attr.data-label]="'Name' | t" *matCellDef="let user">{{ fullName(user) }}</td>
              </ng-container>
              <ng-container matColumnDef="department">
                <th mat-header-cell *matHeaderCellDef>{{ 'Department' | t }}</th>
                <td mat-cell [attr.data-label]="'Department' | t" *matCellDef="let user">{{ user.department || '-' }}</td>
              </ng-container>
              <ng-container matColumnDef="manager">
                <th mat-header-cell *matHeaderCellDef>{{ 'Manager' | t }}</th>
                <td mat-cell [attr.data-label]="'Manager' | t" *matCellDef="let user">{{ user.managerUsername || '-' }}</td>
              </ng-container>
              <ng-container matColumnDef="balances">
                <th mat-header-cell *matHeaderCellDef>{{ 'Balances' | t }}</th>
                <td mat-cell [attr.data-label]="'Balances' | t" *matCellDef="let user">
                  @if (user.role !== 'HRAdmin') {
                    {{ '{annual} annual / {sick} sick' | t: { annual: user.annualLeaveBalance ?? '-', sick: user.sickLeaveBalance ?? '-' } }}
                    @if (user.otherLeaveBalances) {
                      @for (type of leaveTypes.withOwnBalance(); track type.name) {
                        / {{ user.otherLeaveBalances[type.name] ?? type.defaultDays }} {{ type.name | leaveType }}
                      }
                    }
                  } @else {
                    -
                  }
                </td>
              </ng-container>
              <ng-container matColumnDef="createdAt">
                <th mat-header-cell *matHeaderCellDef>{{ 'Created' | t }}</th>
                <td mat-cell [attr.data-label]="'Created' | t" *matCellDef="let user">{{ user.createdAt | localDate: 'time' }}</td>
              </ng-container>
              <ng-container matColumnDef="actions">
                <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">{{ 'Actions' | t }}</span></th>
                <td mat-cell *matCellDef="let user">
                  <button mat-button [matMenuTriggerFor]="userMenu" [attr.aria-label]="'Actions for {name}' | t: { name: user.username }">{{ 'Actions' | t }}</button>
                  <mat-menu #userMenu="matMenu">
                    @if (user.role === 'Employee') {
                      <button mat-menu-item (click)="reassignManager(user)">{{ 'Manager' | t }}</button>
                    }
                    @if (user.role !== 'HRAdmin') {
                      <button mat-menu-item (click)="editProfile(user)">{{ 'Profile' | t }}</button>
                      <button mat-menu-item (click)="adjustBalance(user)">{{ 'Balances' | t }}</button>
                      <a mat-menu-item routerLink="/leave/history" [queryParams]="{ employeeId: user.id }">{{ 'History' | t }}</a>
                      <button mat-menu-item (click)="changeWorkingDays(user)">{{ 'Working days' | t }}</button>
                      @if (user.isActive !== false) {
                        <button mat-menu-item (click)="changeLastWorkingDay(user)">{{ 'Last working day' | t }}</button>
                        <button mat-menu-item (click)="enterLeave(user)">{{ 'Enter leave' | t }}</button>
                        <button mat-menu-item (click)="changeRole(user)">{{ 'Role' | t }}</button>
                      }
                    }
                    @if (user.isLockedOut) {
                      <button mat-menu-item (click)="unlockUser(user)">{{ 'Unlock' | t }}</button>
                    }
                    @if (user.hasTwoFactor && user.username !== ownUsername()) {
                      <button mat-menu-item class="danger" (click)="resetTwoFactor(user)">{{ 'Reset two-step' | t }}</button>
                    }
                    @if (user.username !== ownUsername()) {
                      <button mat-menu-item [class.danger]="user.isActive !== false" (click)="toggleUserStatus(user)">
                        {{ (user.isActive === false ? 'Reactivate' : 'Deactivate') | t }}
                      </button>
                    }
                    <button mat-menu-item class="danger" (click)="resetPassword(user)">{{ 'Reset PW' | t }}</button>
                  </mat-menu>
                </td>
              </ng-container>

              <tr mat-header-row *matHeaderRowDef="userColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: userColumns"></tr>
            </table>
          }
          <app-list-state [loading]="loading()" [loadingMore]="loadingMoreUsers()" [failed]="failed()" [columns]="userColumnNames()" (retry)="load()" />
          @if (nextUserCursor() && !loadingMoreUsers()) {
            <button mat-button (click)="loadMoreUsers()">{{ 'Load more' | t }}</button>
          }
        </mat-card-content>
      </mat-card>

      <app-invitations />
      <app-departments />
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
  private readonly i18n = inject(I18nStore);
  readonly leaveTypes = inject(LeaveTypeStore);
  private readonly departments = inject(DepartmentStore);
  private readonly http = inject(HttpClient);
  private readonly dialog = inject(MatDialog);
  private readonly authStore = inject(AuthStore);
  private readonly snackBar = inject(MatSnackBar);

  readonly loading = signal(true);
  readonly loadingMoreUsers = signal(false);
  readonly failed = signal(false);
  readonly users = signal<AdminUser[]>([]);
  readonly managers = signal<AdminUser[]>([]);
  readonly nextUserCursor = signal<string | null>(null);

  searchQuery = '';
  roleFilter: UserRole | '' = '';
  private lastReload = 0;

  readonly userColumns = ['username', 'role', 'name', 'department', 'manager', 'balances', 'createdAt', 'actions'];
  readonly userColumnNames = computed(() => [
    ...(['Username', 'Role', 'Name', 'Department', 'Manager', 'Balances', 'Created'] as const).map((name) => this.i18n.t(name)),
    ''
  ]);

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
    const reload = ++this.lastReload;
    const page = await this.fetchUsers(this.filter());
    // Somebody who types on asks again, and the answers can come in another order
    if (reload === this.lastReload) {
      this.users.set(page?.items ?? []);
      this.nextUserCursor.set(page?.nextCursor ?? null);
    }
  }

  private filter(): Record<string, string> {
    const q = this.searchQuery.trim();
    return { ...(q && { q }), ...(this.roleFilter && { role: this.roleFilter }) };
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.failed.set(false);
    try {
      const [managersPage] = await Promise.all([this.fetchUsers({ role: 'Manager', limit: '100' }), this.reloadUsers()]);
      // Nobody can work for a deactivated manager
      this.managers.set((managersPage?.items ?? []).filter((manager) => manager.isActive !== false));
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
      const page = await this.fetchUsers({ ...this.filter(), cursor });
      if (this.nextUserCursor() === cursor) {
        this.users.update((list) => [...list, ...(page?.items ?? [])]);
        this.nextUserCursor.set(page?.nextCursor ?? null);
      }
    } finally {
      this.loadingMoreUsers.set(false);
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
      this.snackBar.open(this.i18n.t('Manager updated'), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to update manager'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async changeRole(user: AdminUser): Promise<void> {
    const result = await firstValueFrom(
      this.dialog.open<ChangeRoleDialogComponent, ReassignManagerDialogData, ChangeRoleResult>(
        ChangeRoleDialogComponent, { data: { user, managers: this.otherManagers(user) }, width: '440px' }).afterClosed()
    );
    if (!result) {
      return;
    }

    try {
      await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/admin/users/${user.id}/role`, result));
      this.snackBar.open(this.i18n.t('Role changed'), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to change the role'), this.i18n.t('Close'), { duration: 4000 });
    }
  }

  async changeWorkingDays(user: AdminUser): Promise<void> {
    const workingDays = await firstValueFrom(
      this.dialog.open<WorkingDaysDialogComponent, Pick<ReassignManagerDialogData, 'user'>, string[]>(
        WorkingDaysDialogComponent, { data: { user }, width: '440px' }).afterClosed()
    );
    if (!workingDays) {
      return;
    }

    try {
      await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/admin/users/${user.id}/working-days`, { workingDays }));
      this.snackBar.open(this.i18n.t('Working days saved'), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to save the working days'), this.i18n.t('Close'), { duration: 4000 });
    }
  }

  async changeLastWorkingDay(user: AdminUser): Promise<void> {
    const result = await firstValueFrom(
      this.dialog.open<LastWorkingDayDialogComponent, ReassignManagerDialogData, LastWorkingDayDialogResult>(
        LastWorkingDayDialogComponent, { data: { user, managers: this.otherManagers(user) }, width: '440px' }).afterClosed()
    );
    if (!result) {
      return;
    }

    try {
      const { data } = await firstValueFrom(
        this.http.patch<ApiResponse<LastWorkingDayResult>>(`${API_BASE_URL}/api/admin/users/${user.id}/last-working-day`, result)
      );
      const text = result.lastWorkingDay === null || !data
        ? this.i18n.t('The last working day was removed')
        : [
            this.i18n.t('Requests cancelled: {cancelled}, shortened: {shortened}. Annual days left: {left}.', {
              cancelled: data.cancelledRequests, shortened: data.shortenedRequests, left: data.annualDaysLeft
            }),
            ...(data.annualDaysTooMany > 0 ? [this.i18n.t('Annual days used too many: {count}', { count: data.annualDaysTooMany })] : [])
          ].join(' ');
      this.snackBar.open(text, this.i18n.t('Close'), { duration: 10_000 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to save the last working day'), this.i18n.t('Close'), { duration: 4000 });
    }
  }

  private otherManagers(user: AdminUser): AdminUser[] {
    return this.managers().filter((manager) => manager.id !== user.id);
  }

  async editProfile(user: AdminUser): Promise<void> {
    const result = await firstValueFrom(
      this.dialog.open<EditProfileDialogComponent, AdminUser, EditProfileResult>(
        EditProfileDialogComponent, { data: user, width: '400px' }).afterClosed()
    );
    if (!result) {
      return;
    }

    try {
      await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/admin/users/${user.id}/profile`, result));
      this.snackBar.open(this.i18n.t('Profile updated'), this.i18n.t('Close'), { duration: 2500 });
      // It counts the people
      this.departments.load().catch(() => undefined);
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to update the profile'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async enterLeave(user: AdminUser): Promise<void> {
    const result = await firstValueFrom(
      this.dialog.open<EditLeaveDialogComponent, EditLeaveData, EditLeaveResult>(
        EditLeaveDialogComponent, { data: { enterFor: this.fullName(user) }, width: '480px' }).afterClosed()
    );
    if (!result) {
      return;
    }

    const { leaveType, startDate, endDate, reason, halfDay } = result;
    try {
      await firstValueFrom(this.http.post(
        `${API_BASE_URL}/api/leave-requests`, { leaveType, startDate, endDate, reason, halfDay, employeeId: user.id }));
      this.snackBar.open(this.i18n.t('Leave entered'), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to enter leave'), this.i18n.t('Close'), { duration: 4000 });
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
      this.snackBar.open(this.i18n.t('Leave balances updated'), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to update balances'), this.i18n.t('Close'), { duration: 3000 });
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
      this.snackBar.open(this.i18n.t('Password reset for {name}', { name: user.username }), this.i18n.t('Close'), { duration: 3000 });
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to reset password'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async toggleUserStatus(user: AdminUser): Promise<void> {
    const isActive = user.isActive === false;
    let replacementManagerUsername: string | null = null;
    if (!isActive) {
      const replacement = await firstValueFrom(
        this.dialog.open<DeactivateUserDialogComponent, ReassignManagerDialogData, string>(
          DeactivateUserDialogComponent,
          { data: { user, managers: this.otherManagers(user) }, width: '440px' }
        ).afterClosed()
      );
      if (replacement === undefined) {
        return;
      }
      replacementManagerUsername = replacement || null;
    }

    try {
      await firstValueFrom(
        this.http.patch(`${API_BASE_URL}/api/admin/users/${user.id}/status`, { isActive, replacementManagerUsername })
      );
      this.snackBar.open(
        this.i18n.t(isActive ? 'User account reactivated' : 'User account deactivated'),
        this.i18n.t('Close'),
        { duration: 2500 }
      );
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to update user status'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async unlockUser(user: AdminUser): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/admin/users/${user.id}/unlock`, null));
      this.snackBar.open(this.i18n.t('User account unlocked'), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Failed to unlock user'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  readonly ownUsername = computed(() => this.authStore.session()?.username);

  async resetTwoFactor(user: AdminUser): Promise<void> {
    const data: ConfirmDialogData = {
      title: this.i18n.t('Turn off two-step sign-in of {name}?', { name: user.username }),
      text: this.i18n.t('Only do this when you are sure who asks: signing in then needs only the password.'),
      confirm: this.i18n.t('Turn off'),
      dismiss: this.i18n.t('Close')
    };
    if (!(await firstValueFrom(this.dialog.open(ConfirmDialogComponent, { data }).afterClosed()))) {
      return;
    }

    try {
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/admin/users/${user.id}/two-factor/reset`, null));
      this.snackBar.open(this.i18n.t('Two-step sign-in turned off'), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Something went wrong'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  private async fetchUsers(params: Record<string, string>): Promise<Page<AdminUser> | null> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<Page<AdminUser>>>(`${API_BASE_URL}/api/admin/users`, { params })
    );
    return response.data;
  }

  fullName(user: AdminUser): string {
    return [user.firstName, user.lastName].filter(Boolean).join(' ') || '-';
  }
}
