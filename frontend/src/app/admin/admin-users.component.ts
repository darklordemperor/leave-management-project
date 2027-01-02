import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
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
import { I18nStore, Text } from '../core/i18n.store';
import {
  ActivityLog,
  AdminUser,
  ApiResponse,
  ImportInvitationsResult,
  Invitation,
  LastWorkingDayResult,
  LeavePolicy,
  LoginAttempt,
  Page,
  PublicHoliday,
  RolloverPreview,
  UserRole,
  YearlyRollover
} from '../core/models';
import { LOCALES } from '../shared/date-only';
import { saveBlob } from '../shared/save-blob';
import { ListStateComponent } from '../shared/list-state.component';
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
  ImportInvitationsDialogComponent,
  LastWorkingDayDialogComponent,
  LastWorkingDayDialogResult,
  RolloverPreviewDialogComponent,
  WorkingDaysDialogComponent
} from './people-dialogs.component';
import { EditLeaveData, EditLeaveDialogComponent, EditLeaveResult } from '../employee/edit-leave-dialog.component';
import { ActivityArchivesComponent } from './activity-archives.component';
import { BlockedPeriodsComponent } from './blocked-periods.component';
import { DepartmentsComponent } from './departments.component';
import { FailedEventsComponent } from './failed-events.component';
import { LeaveTypesComponent } from './leave-types.component';
import { WebhooksComponent } from './webhooks.component';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { ConfirmDialogComponent, ConfirmDialogData } from '../shared/confirm-dialog.component';
import { TranslatePipe } from '../shared/translate.pipe';

@Component({
  selector: 'app-admin-users',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatMenuModule,
    MatSelectModule,
    MatSnackBarModule,
    MatTableModule,
    ActivityArchivesComponent,
    BlockedPeriodsComponent,
    FailedEventsComponent,
    WebhooksComponent,
    DepartmentsComponent,
    LeaveTypeNamePipe,
    LeaveTypesComponent,
    ListStateComponent,
    ReadableDatesPipe,
    TranslatePipe
  ],
  template: `
    <section class="content-layout admin-grid">
      <mat-card>
        <mat-card-header>
          <h1 mat-card-title>{{ 'Users' | t }}</h1>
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
            <button mat-stroked-button (click)="downloadCsv('leave-requests.csv')">{{ 'Export Leave CSV' | t }}</button>
            <button mat-stroked-button (click)="downloadCsv('activity-logs.csv')">{{ 'Export Activity CSV' | t }}</button>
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
                <td mat-cell [attr.data-label]="'Created' | t" *matCellDef="let user">{{ formatDate(user.createdAt) }}</td>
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

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>{{ 'Yearly leave rollover' | t }}</h2>
        </mat-card-header>
        <mat-card-content>
          <form class="inline-form" [formGroup]="rolloverForm" (ngSubmit)="previewRollover()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Year' | t }}</mat-label>
              <input matInput type="number" min="2020" max="2100" formControlName="year" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Annual entitlement' | t }}</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="annualEntitlement" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Carry-over cap' | t }}</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="maxCarryOverDays" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Sick entitlement' | t }}</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="sickEntitlement" />
            </mat-form-field>
            <button mat-flat-button type="submit">{{ 'Preview' | t }}</button>
          </form>
          @if (rollovers().length > 0) {
            <table mat-table [dataSource]="rollovers()" class="data-table">
              <ng-container matColumnDef="year">
                <th mat-header-cell *matHeaderCellDef>{{ 'Year' | t }}</th>
                <td mat-cell [attr.data-label]="'Year' | t" *matCellDef="let r">{{ r.year }}</td>
              </ng-container>
              <ng-container matColumnDef="employees">
                <th mat-header-cell *matHeaderCellDef>{{ 'Employees' | t }}</th>
                <td mat-cell [attr.data-label]="'Employees' | t" *matCellDef="let r">{{ r.employeesUpdated }}</td>
              </ng-container>
              <ng-container matColumnDef="rules">
                <th mat-header-cell *matHeaderCellDef>{{ 'Rules' | t }}</th>
                <td mat-cell [attr.data-label]="'Rules' | t" *matCellDef="let r">{{ '+{annual} annual (cap {cap}), {sick} sick' | t: { annual: r.annualEntitlement, cap: r.maxCarryOverDays, sick: r.sickEntitlement } }}</td>
              </ng-container>
              <ng-container matColumnDef="executedAt">
                <th mat-header-cell *matHeaderCellDef>{{ 'Completed' | t }}</th>
                <td mat-cell [attr.data-label]="'Completed' | t" *matCellDef="let r">{{ formatDate(r.executedAt) }}</td>
              </ng-container>
              <tr mat-header-row *matHeaderRowDef="rolloverColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: rolloverColumns"></tr>
            </table>
          }
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>{{ 'Registration invitations' | t }}</h2>
        </mat-card-header>
        <mat-card-content>
          <form class="inline-form" [formGroup]="inviteForm" (ngSubmit)="createInvitation()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Role' | t }}</mat-label>
              <mat-select formControlName="role">
                <mat-option value="Employee">{{ 'Employee' | t }}</mat-option>
                <mat-option value="Manager">{{ 'Manager' | t }}</mat-option>
                <mat-option value="HRAdmin">{{ 'HRAdmin' | t }}</mat-option>
              </mat-select>
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'For whom (optional)' | t }}</mat-label>
              <input matInput formControlName="name" maxlength="200" />
            </mat-form-field>
            @if (inviteForm.controls.role.value === 'Employee') {
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>{{ 'Manager username (optional)' | t }}</mat-label>
                <input matInput formControlName="managerUsername" />
              </mat-form-field>
            }
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Expires in (days)' | t }}</mat-label>
              <input matInput type="number" min="1" max="90" formControlName="expiresInDays" />
            </mat-form-field>
            <button mat-flat-button type="submit">{{ 'Create invitation' | t }}</button>
            <input #invitationFile type="file" hidden accept=".csv" (change)="importInvitations($event)" />
            <button mat-stroked-button type="button" (click)="invitationFile.click()">{{ 'Invite many from a file' | t }}</button>
          </form>

          <p class="muted">{{ 'A .csv file with a line for each person: name,role,manager. For example Eli Employee,Employee,mina. You see every line before anything is created.' | t }}</p>

          @if (invitations().length > 0) {
            <table mat-table [dataSource]="invitations()" class="data-table">
              <ng-container matColumnDef="code">
                <th mat-header-cell *matHeaderCellDef>{{ 'Code' | t }}</th>
                <td mat-cell [attr.data-label]="'Code' | t" *matCellDef="let inv"><code>{{ inv.code }}</code></td>
              </ng-container>
              <ng-container matColumnDef="name">
                <th mat-header-cell *matHeaderCellDef>{{ 'For whom' | t }}</th>
                <td mat-cell [attr.data-label]="'For whom' | t" *matCellDef="let inv">{{ inv.name || '-' }}</td>
              </ng-container>
              <ng-container matColumnDef="role">
                <th mat-header-cell *matHeaderCellDef>{{ 'Role' | t }}</th>
                <td mat-cell [attr.data-label]="'Role' | t" *matCellDef="let inv">{{ inv.role | t }}</td>
              </ng-container>
              <ng-container matColumnDef="manager">
                <th mat-header-cell *matHeaderCellDef>{{ 'Manager' | t }}</th>
                <td mat-cell [attr.data-label]="'Manager' | t" *matCellDef="let inv">{{ inv.managerUsername || '-' }}</td>
              </ng-container>
              <ng-container matColumnDef="status">
                <th mat-header-cell *matHeaderCellDef>{{ 'Status' | t }}</th>
                <td mat-cell [attr.data-label]="'Status' | t" *matCellDef="let inv">{{ (inv.usedAt ? 'Used' : 'Active') | t }}</td>
              </ng-container>
              <ng-container matColumnDef="actions">
                <th mat-header-cell *matHeaderCellDef></th>
                <td mat-cell *matCellDef="let inv">
                  @if (!inv.usedAt) {
                    <button mat-button class="danger" (click)="revokeInvitation(inv)">{{ 'Revoke' | t }}</button>
                  }
                </td>
              </ng-container>
              <tr mat-header-row *matHeaderRowDef="inviteColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: inviteColumns"></tr>
            </table>
          }
          @if (nextInvitationCursor()) {
            <button mat-button (click)="loadMoreInvitations()">{{ 'Load more' | t }}</button>
          }
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>{{ 'Public holidays' | t }}</h2>
        </mat-card-header>
        <mat-card-content>
          <form class="inline-form" [formGroup]="holidayForm" (ngSubmit)="addHoliday()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Date' | t }}</mat-label>
              <input matInput type="date" formControlName="date" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Holiday name' | t }}</mat-label>
              <input matInput formControlName="name" maxlength="150" />
            </mat-form-field>
            <button mat-flat-button type="submit">{{ 'Add holiday' | t }}</button>
            <input #holidayFile type="file" hidden accept=".csv,.ics" (change)="importHolidays($event)" />
            <button mat-stroked-button type="button" (click)="holidayFile.click()">{{ 'Import a file' | t }}</button>
          </form>

          <p class="muted">{{ 'A .csv file with lines such as 2027-04-13,Songkran or a calendar file (.ics) adds a whole year.' | t }}</p>
          @if (holidays().length > 0) {
            <table mat-table [dataSource]="holidays()" class="data-table">
              <ng-container matColumnDef="date">
                <th mat-header-cell *matHeaderCellDef>{{ 'Date' | t }}</th>
                <td mat-cell [attr.data-label]="'Date' | t" *matCellDef="let h">{{ h.date | readableDates }}</td>
              </ng-container>
              <ng-container matColumnDef="name">
                <th mat-header-cell *matHeaderCellDef>{{ 'Name' | t }}</th>
                <td mat-cell [attr.data-label]="'Name' | t" *matCellDef="let h">{{ h.name }}</td>
              </ng-container>
              <ng-container matColumnDef="actions">
                <th mat-header-cell *matHeaderCellDef></th>
                <td mat-cell *matCellDef="let h">
                  <button mat-button class="danger" (click)="deleteHoliday(h)">{{ 'Remove' | t }}</button>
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
          <h2 mat-card-title>{{ 'Activity log' | t }}</h2>
        </mat-card-header>
        <mat-card-content>
          @if (activityLogs().length > 0) {
            <table mat-table [dataSource]="activityLogs()" class="data-table">
              <ng-container matColumnDef="createdAt">
                <th mat-header-cell *matHeaderCellDef>{{ 'Date' | t }}</th>
                <td mat-cell [attr.data-label]="'Date' | t" *matCellDef="let log">{{ formatDate(log.createdAt) }}</td>
              </ng-container>
              <ng-container matColumnDef="actor">
                <th mat-header-cell *matHeaderCellDef>{{ 'User' | t }}</th>
                <td mat-cell [attr.data-label]="'User' | t" *matCellDef="let log">{{ log.actorUsername }}</td>
              </ng-container>
              <ng-container matColumnDef="action">
                <th mat-header-cell *matHeaderCellDef>{{ 'Action' | t }}</th>
                <td mat-cell [attr.data-label]="'Action' | t" *matCellDef="let log">{{ actionLabel(log.action) }}</td>
              </ng-container>
              <ng-container matColumnDef="message">
                <th mat-header-cell *matHeaderCellDef>{{ 'Details' | t }}</th>
                <td mat-cell [attr.data-label]="'Details' | t" *matCellDef="let log">{{ log.message | readableDates }}</td>
              </ng-container>

              <tr mat-header-row *matHeaderRowDef="activityColumns"></tr>
              <tr mat-row *matRowDef="let row; columns: activityColumns"></tr>
            </table>
          }
          <app-list-state
            [loading]="loading()"
            [loadingMore]="loadingMore()"
            [columns]="activityColumnNames()"
            [failed]="failed()"
            [empty]="activityLogs().length === 0"
            icon="history"
            [text]="'Nothing has happened yet.' | t"
            (retry)="load()" />
          @if (nextActivityCursor() && !loadingMore()) {
            <button mat-button (click)="loadMoreActivity()">{{ 'Load more' | t }}</button>
          }
        </mat-card-content>
      </mat-card>

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>{{ 'Leave policy' | t }}</h2>
        </mat-card-header>
        <mat-card-content>
          <form class="inline-form policy" [formGroup]="policyForm" (ngSubmit)="savePolicy()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Default annual days' | t }}</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="defaultAnnualDays" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Default sick days' | t }}</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="defaultSickDays" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Annual min notice (days)' | t }}</mat-label>
              <input matInput type="number" min="0" max="365" formControlName="annualMinNoticeDays" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Sick leave needs a file from (days)' | t }}</mat-label>
              <input matInput type="number" min="0" step="0.5" formControlName="sickAttachmentThresholdDays" />
              <mat-hint>{{ '0 for never' | t }}</mat-hint>
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Carried-over days expire after' | t }}</mat-label>
              <input matInput formControlName="carryOverExpiry" maxlength="5" placeholder="03-31" />
              <mat-hint>{{ 'Month and day. Empty for never' | t }}</mat-hint>
              <mat-error>{{ 'Write month and day like 03-31' | t }}</mat-error>
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Delete leave files after (months)' | t }}</mat-label>
              <input matInput type="number" min="0" max="240" formControlName="attachmentRetentionMonths" />
              <mat-hint>{{ '0 keeps them' | t }}</mat-hint>
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Delete notifications after (months)' | t }}</mat-label>
              <input matInput type="number" min="0" max="240" formControlName="notificationRetentionMonths" />
              <mat-hint>{{ '0 keeps them' | t }}</mat-hint>
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Move the activity log to files after (months)' | t }}</mat-label>
              <input matInput type="number" min="0" max="240" formControlName="activityLogRetentionMonths" />
              <mat-hint>{{ '0 keeps it in the list' | t }}</mat-hint>
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'HR also approves leave from (days)' | t }}</mat-label>
              <input matInput type="number" min="0" max="365" step="0.5" formControlName="secondApprovalDays" />
              <mat-hint>{{ '0 for never' | t }}</mat-hint>
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Time off for overtime expires after (days)' | t }}</mat-label>
              <input matInput type="number" min="1" max="365" formControlName="compensatoryDaysValidFor" />
            </mat-form-field>
            <fieldset formArrayName="serviceSteps">
              <legend>{{ 'More annual days by years of service' | t }}</legend>
              <p class="muted">{{ 'From the next yearly rollover on. Only the highest step that somebody has reached counts.' | t }}</p>
              @for (step of serviceSteps.controls; track step; let index = $index) {
                <div class="step" [formGroupName]="index">
                  <mat-form-field appearance="outline" subscriptSizing="dynamic">
                    <mat-label>{{ 'After years' | t }}</mat-label>
                    <input matInput type="number" min="1" max="60" formControlName="years" />
                  </mat-form-field>
                  <mat-form-field appearance="outline" subscriptSizing="dynamic">
                    <mat-label>{{ 'Extra days' | t }}</mat-label>
                    <input matInput type="number" min="0.5" max="365" step="0.5" formControlName="extraDays" />
                  </mat-form-field>
                  <button mat-button type="button" class="danger" [attr.aria-label]="'Remove step {number}' | t: { number: index + 1 }" (click)="removeStep(index)">{{ 'Remove' | t }}</button>
                </div>
              }
              @if (serviceSteps.length < 10) {
                <button mat-stroked-button type="button" (click)="addStep()">{{ 'Add a step' | t }}</button>
              }
            </fieldset>
            <mat-checkbox formControlName="scaleByWorkingDays">{{ 'Who works on fewer than five days a week gets fewer days from the next year on' | t }}</mat-checkbox>
            <mat-checkbox formControlName="prorateFirstYear">{{ 'Who joins during the year gets annual days only for the months that are left' | t }}</mat-checkbox>
            <button mat-flat-button type="submit">{{ 'Save policy' | t }}</button>
          </form>
        </mat-card-content>
      </mat-card>

      <app-leave-types />
      <app-departments />
      <app-blocked-periods />
      <app-webhooks />
      <app-failed-events />
      <app-activity-archives />

      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>{{ 'Login audit history' | t }}</h2>
        </mat-card-header>
        <mat-card-content>
          @if (loginHistory().length > 0) {
            <table mat-table [dataSource]="loginHistory()" class="data-table">
              <ng-container matColumnDef="createdAt">
                <th mat-header-cell *matHeaderCellDef>{{ 'Date' | t }}</th>
                <td mat-cell [attr.data-label]="'Date' | t" *matCellDef="let item">{{ formatDate(item.createdAt) }}</td>
              </ng-container>
              <ng-container matColumnDef="username">
                <th mat-header-cell *matHeaderCellDef>{{ 'Username' | t }}</th>
                <td mat-cell [attr.data-label]="'Username' | t" *matCellDef="let item">{{ item.username }}</td>
              </ng-container>
              <ng-container matColumnDef="result">
                <th mat-header-cell *matHeaderCellDef>{{ 'Result' | t }}</th>
                <td mat-cell [attr.data-label]="'Result' | t" *matCellDef="let item">{{ (item.succeeded ? 'Succeeded' : (item.failureReason || 'Failed')) | readableDates }}</td>
              </ng-container>
              <ng-container matColumnDef="ip">
                <th mat-header-cell *matHeaderCellDef>{{ 'IP' | t }}</th>
                <td mat-cell [attr.data-label]="'IP' | t" *matCellDef="let item">{{ item.ipAddress || '-' }}</td>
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

    fieldset {
      display: grid;
      flex: 1 1 100%;
      gap: 12px;
      justify-items: start;
      margin: 0;
      padding: 12px 16px;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;
    }

    fieldset p {
      margin: 0;
    }

    .step {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
    }

    /* Its labels are long */
    .policy mat-form-field {
      flex: 1 1 290px;
      max-width: 380px;
    }

    .policy .step mat-form-field {
      flex: 0 1 150px;
    }
  `]
})
export class AdminUsersComponent implements OnInit {
  private readonly i18n = inject(I18nStore);
  readonly leaveTypes = inject(LeaveTypeStore);
  private readonly departments = inject(DepartmentStore);
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly dialog = inject(MatDialog);
  private readonly authStore = inject(AuthStore);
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
  readonly nextInvitationCursor = signal<string | null>(null);
  readonly holidays = signal<PublicHoliday[]>([]);
  readonly activityLogs = signal<ActivityLog[]>([]);
  readonly nextActivityCursor = signal<string | null>(null);
  readonly loginHistory = signal<LoginAttempt[]>([]);

  searchQuery = '';
  roleFilter: UserRole | '' = '';

  readonly userColumns = ['username', 'role', 'name', 'department', 'manager', 'balances', 'createdAt', 'actions'];
  readonly userColumnNames = computed(() => [
    ...(['Username', 'Role', 'Name', 'Department', 'Manager', 'Balances', 'Created'] as const).map((name) => this.i18n.t(name)),
    ''
  ]);
  readonly rolloverColumns = ['year', 'employees', 'rules', 'executedAt'];
  readonly inviteColumns = ['code', 'name', 'role', 'manager', 'status', 'actions'];
  readonly holidayColumns = ['date', 'name', 'actions'];
  readonly activityColumns = ['createdAt', 'actor', 'action', 'message'];
  readonly activityColumnNames = computed(() =>
    (['Date', 'User', 'Action', 'Details'] as const).map((name) => this.i18n.t(name))
  );
  readonly loginColumns = ['createdAt', 'username', 'result', 'ip'];

  readonly policyForm = this.fb.nonNullable.group({
    defaultAnnualDays: [10, [Validators.required, Validators.min(0)]],
    defaultSickDays: [5, [Validators.required, Validators.min(0)]],
    annualMinNoticeDays: [0, [Validators.required, Validators.min(0), Validators.max(365)]],
    sickAttachmentThresholdDays: [0, [Validators.required, Validators.min(0)]],
    prorateFirstYear: [true],
    carryOverExpiry: ['', Validators.pattern(/^(0[1-9]|1[0-2])-(0[1-9]|[12]\d|3[01])$/)],
    attachmentRetentionMonths: [0, [Validators.required, Validators.min(0), Validators.max(240)]],
    notificationRetentionMonths: [0, [Validators.required, Validators.min(0), Validators.max(240)]],
    activityLogRetentionMonths: [0, [Validators.required, Validators.min(0), Validators.max(240)]],
    secondApprovalDays: [0, [Validators.required, Validators.min(0), Validators.max(365)]],
    compensatoryDaysValidFor: [90, [Validators.required, Validators.min(1), Validators.max(365)]],
    scaleByWorkingDays: [false],
    serviceSteps: this.fb.array<ReturnType<typeof this.newStep>>([])
  });
  readonly serviceSteps = this.policyForm.controls.serviceSteps;
  /** What is saved, to ask before a change that deletes files. */
  private savedRetention = 0;

  readonly rolloverForm = this.fb.nonNullable.group({
    year: [new Date().getFullYear() + 1, [Validators.required, Validators.min(2020), Validators.max(2100)]],
    annualEntitlement: [10, [Validators.required, Validators.min(0)]],
    maxCarryOverDays: [5, [Validators.required, Validators.min(0)]],
    sickEntitlement: [5, [Validators.required, Validators.min(0)]]
  });

  readonly inviteForm = this.fb.nonNullable.group({
    role: ['Employee' as UserRole, Validators.required],
    name: [''],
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
      // Nobody can work for a deactivated manager
      this.managers.set((managersPage?.items ?? []).filter((manager) => manager.isActive !== false));
      this.nextUserCursor.set(usersPage?.nextCursor ?? null);
      this.activityLogs.set(activity?.items ?? []);
      this.nextActivityCursor.set(activity?.nextCursor ?? null);
      this.invitations.set(invitesPage.data?.items ?? []);
      this.nextInvitationCursor.set(invitesPage.data?.nextCursor ?? null);
      this.holidays.set(holidays.data ?? []);
      this.rollovers.set(rollovers.data ?? []);
      this.loginHistory.set(loginRes.data?.items ?? []);
      if (policyRes.data) {
        this.policyForm.patchValue({
          defaultAnnualDays: policyRes.data.defaultAnnualDays,
          defaultSickDays: policyRes.data.defaultSickDays,
          annualMinNoticeDays: policyRes.data.annualMinNoticeDays,
          sickAttachmentThresholdDays: policyRes.data.sickAttachmentThresholdDays,
          prorateFirstYear: policyRes.data.prorateFirstYear ?? true,
          carryOverExpiry: policyRes.data.carryOverExpiry ?? '',
          attachmentRetentionMonths: policyRes.data.attachmentRetentionMonths ?? 0,
          notificationRetentionMonths: policyRes.data.notificationRetentionMonths ?? 0,
          activityLogRetentionMonths: policyRes.data.activityLogRetentionMonths ?? 0,
          secondApprovalDays: policyRes.data.secondApprovalDays ?? 0,
          compensatoryDaysValidFor: policyRes.data.compensatoryDaysValidFor ?? 90,
          scaleByWorkingDays: policyRes.data.scaleByWorkingDays ?? false
        });
        this.serviceSteps.clear();
        for (const { years, extraDays } of policyRes.data.serviceSteps ?? []) {
          this.serviceSteps.push(this.newStep(years, extraDays));
        }
        this.savedRetention = policyRes.data.attachmentRetentionMonths ?? 0;
        if (this.rolloverForm.pristine) {
          this.rolloverForm.patchValue({
            annualEntitlement: policyRes.data.defaultAnnualDays,
            sickEntitlement: policyRes.data.defaultSickDays
          });
        }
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
        this.http.get(`${API_BASE_URL}/api/admin/reports/${file}`, {
          params: { lang: this.i18n.lang() },
          responseType: 'blob'
        })
      );
      saveBlob(blob, file);
    } catch {
      this.snackBar.open(this.i18n.t('Failed to export {file}', { file }), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  private newStep(years: number | null = null, extraDays: number | null = null) {
    return this.fb.group({
      years: [years, [Validators.required, Validators.min(1), Validators.max(60)]],
      extraDays: [extraDays, [Validators.required, Validators.min(0.5), Validators.max(365)]]
    });
  }

  addStep(): void {
    this.serviceSteps.push(this.newStep());
  }

  removeStep(index: number): void {
    this.serviceSteps.removeAt(index);
  }

  async savePolicy(): Promise<void> {
    if (this.policyForm.invalid) {
      this.policyForm.markAllAsTouched();
      return;
    }

    const months = this.policyForm.controls.attachmentRetentionMonths.value;
    if (months > 0 && (this.savedRetention === 0 || months < this.savedRetention)) {
      const data: ConfirmDialogData = {
        title: this.i18n.t('Delete old leave files?'),
        text: this.i18n.t(
          'Files of leave that ended more than {months} months ago are deleted within the next hours, and nobody can get them back.', { months }),
        confirm: this.i18n.t('Save policy'),
        dismiss: this.i18n.t('Cancel')
      };
      if (!(await firstValueFrom(this.dialog.open(ConfirmDialogComponent, { data }).afterClosed()))) {
        return;
      }
    }

    try {
      await firstValueFrom(this.http.put(`${API_BASE_URL}/api/leave-policy`, this.policyForm.getRawValue()));
      this.savedRetention = months;
      this.snackBar.open(this.i18n.t('Leave policy saved'), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to save policy'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async previewRollover(): Promise<void> {
    if (this.rolloverForm.invalid) {
      return;
    }

    try {
      const response = await firstValueFrom(
        this.http.post<ApiResponse<RolloverPreview>>(`${API_BASE_URL}/api/admin/rollover/preview`, this.rolloverForm.getRawValue())
      );
      const confirmed = await firstValueFrom(
        this.dialog.open<RolloverPreviewDialogComponent, RolloverPreview, boolean>(
          RolloverPreviewDialogComponent, { data: response.data, width: '900px', maxWidth: '95vw' }).afterClosed()
      );
      if (confirmed) {
        await this.runRollover();
      }
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Rollover failed'), this.i18n.t('Close'), { duration: 8000 });
    }
  }

  private async runRollover(): Promise<void> {

    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<YearlyRollover>>(`${API_BASE_URL}/api/admin/rollover`, this.rolloverForm.getRawValue())
      );
      if (res.data) {
        this.snackBar.open(this.i18n.t('Rollover for {year} updated {count} employees', { year: res.data.year, count: res.data.employeesUpdated }), this.i18n.t('Close'), { duration: 3500 });
        await this.load();
      }
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Rollover failed'), this.i18n.t('Close'), { duration: 8000 });
    }
  }

  async createInvitation(): Promise<void> {
    if (this.inviteForm.invalid) {
      return;
    }

    const { role, name, managerUsername, expiresInDays } = this.inviteForm.getRawValue();
    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<Invitation>>(`${API_BASE_URL}/api/admin/invitations`, {
          role,
          managerUsername: role === 'Employee' && managerUsername.trim() ? managerUsername.trim() : null,
          expiresInDays,
          name: name.trim() || null
        })
      );
      if (res.data) {
        this.invitations.update((list) => [res.data!, ...list]);
        this.snackBar.open(this.i18n.t('Invitation created: {code}', { code: res.data.code }), this.i18n.t('Close'), { duration: 4000 });
      }
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to create invitation'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async importInvitations(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) {
      return;
    }

    const send = (checkOnly: boolean) => {
      const body = new FormData();
      body.append('file', file);
      return firstValueFrom(this.http.post<ApiResponse<ImportInvitationsResult>>(
        `${API_BASE_URL}/api/admin/invitations/import`, body,
        { params: { expiresInDays: this.inviteForm.controls.expiresInDays.value, checkOnly } }));
    };
    const ask = (data: ImportInvitationsResult | null) => firstValueFrom(
      this.dialog.open<ImportInvitationsDialogComponent, ImportInvitationsResult | null, boolean>(
        ImportInvitationsDialogComponent, { data, width: '760px', maxWidth: '95vw' }).afterClosed());
    try {
      if (!(await ask((await send(true)).data))) {
        return;
      }

      const { data } = await send(false);
      if (!data?.created.length) {
        // Meanwhile a manager of the file was deactivated
        await ask(data);
        return;
      }

      this.invitations.update((list) => [...data.created, ...list]);
      this.snackBar.open(this.i18n.t('Invitations created: {count}', { count: data.created.length }), this.i18n.t('Close'), { duration: 4000 });
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to create invitation'), this.i18n.t('Close'), { duration: 6000 });
    }
  }

  async loadMoreInvitations(): Promise<void> {
    const cursor = this.nextInvitationCursor();
    if (!cursor) {
      return;
    }

    const response = await firstValueFrom(
      this.http.get<ApiResponse<Page<Invitation>>>(`${API_BASE_URL}/api/admin/invitations`, { params: { cursor } }));
    if (this.nextInvitationCursor() === cursor) {
      this.invitations.update((list) => [...list, ...(response.data?.items ?? [])]);
      this.nextInvitationCursor.set(response.data?.nextCursor ?? null);
    }
  }

  async revokeInvitation(inv: Invitation): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/admin/invitations/${inv.id}`));
      this.invitations.update((list) => list.filter((i) => i.id !== inv.id));
      this.snackBar.open(this.i18n.t('Invitation revoked'), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to revoke invitation'), this.i18n.t('Close'), { duration: 3000 });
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
        this.snackBar.open(this.i18n.t('Public holiday added') + this.adjusted(res.data.leaveAdjusted), this.i18n.t('Close'), { duration: 4000 });
      }
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to add public holiday'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async importHolidays(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    // So the same file can be chosen again after it was corrected
    input.value = '';
    if (!file) {
      return;
    }

    const body = new FormData();
    body.append('file', file);
    try {
      const url = `${API_BASE_URL}/api/public-holidays`;
      const res = await firstValueFrom(
        this.http.post<ApiResponse<{ added: number; skipped: number; leaveAdjusted?: number }>>(`${url}/import`, body)
      );
      this.snackBar.open(
        this.i18n.t('{added} holidays added, {skipped} were there already', { added: res.data?.added, skipped: res.data?.skipped })
          + this.adjusted(res.data?.leaveAdjusted),
        this.i18n.t('Close'), { duration: 6000 });
      this.holidays.set((await firstValueFrom(this.http.get<ApiResponse<PublicHoliday[]>>(url))).data ?? []);
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to import holidays'), this.i18n.t('Close'), { duration: 6000 });
    }
  }

  /** People with leave on a new holiday get the day back. */
  private adjusted(count = 0): string {
    return count > 0 ? `. ${this.i18n.t('Leave requests that got days back: {count}', { count })}` : '';
  }

  async deleteHoliday(holiday: PublicHoliday): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/public-holidays/${holiday.id}`));
      this.holidays.update((list) => list.filter((h) => h.id !== holiday.id));
      this.snackBar.open(this.i18n.t('Public holiday removed'), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to remove public holiday'), this.i18n.t('Close'), { duration: 3000 });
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
      this.snackBar.open(this.errorMessage(error, 'Failed to update manager'), this.i18n.t('Close'), { duration: 3000 });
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
      this.snackBar.open(this.errorMessage(error, 'Failed to change the role'), this.i18n.t('Close'), { duration: 4000 });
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
      this.snackBar.open(this.errorMessage(error, 'Failed to save the working days'), this.i18n.t('Close'), { duration: 4000 });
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
      this.snackBar.open(this.errorMessage(error, 'Failed to save the last working day'), this.i18n.t('Close'), { duration: 4000 });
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
      this.snackBar.open(this.errorMessage(error, 'Failed to update the profile'), this.i18n.t('Close'), { duration: 3000 });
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
      this.snackBar.open(this.errorMessage(error, 'Failed to enter leave'), this.i18n.t('Close'), { duration: 4000 });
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
      this.snackBar.open(this.errorMessage(error, 'Failed to update balances'), this.i18n.t('Close'), { duration: 3000 });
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
      this.snackBar.open(this.errorMessage(error, 'Failed to reset password'), this.i18n.t('Close'), { duration: 3000 });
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
      this.snackBar.open(this.errorMessage(error, 'Failed to update user status'), this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async unlockUser(user: AdminUser): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/admin/users/${user.id}/unlock`, null));
      this.snackBar.open(this.i18n.t('User account unlocked'), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.errorMessage(error, 'Failed to unlock user'), this.i18n.t('Close'), { duration: 3000 });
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
      this.snackBar.open(this.errorMessage(error, 'Something went wrong'), this.i18n.t('Close'), { duration: 3000 });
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

  private errorMessage(error: unknown, fallback: Text): string {
    return error instanceof HttpErrorResponse && error.error?.message
      ? this.i18n.fromApi(error.error.message)
      : this.i18n.t(fallback);
  }

  fullName(user: AdminUser): string {
    return [user.firstName, user.lastName].filter(Boolean).join(' ') || '-';
  }

  formatDate(value: string): string {
    return new Intl.DateTimeFormat(LOCALES[this.i18n.lang()], {
      dateStyle: 'medium',
      timeStyle: 'short'
    }).format(new Date(value));
  }

  actionLabel(action: ActivityLog['action']): string {
    return this.i18n.fromApi(action.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/\bHr\b/, 'HR'));
  }
}
