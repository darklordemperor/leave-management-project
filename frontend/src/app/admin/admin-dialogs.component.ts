import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { DepartmentStore } from '../core/department.store';
import { LeaveTypeStore } from '../core/leave-type.store';
import { AdminUser } from '../core/models';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

export interface ReassignManagerDialogData {
  user: AdminUser;
  managers: AdminUser[];
}

@Component({
  selector: 'app-reassign-manager-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatSelectModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Assign manager for {name}' | t: { name: data.user.username } }}</h2>
    <mat-dialog-content>
      <form class="dialog-form" [formGroup]="form" id="reassign-manager-form" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Manager' | t }}</mat-label>
          <mat-select formControlName="managerUsername">
            <mat-option value="">{{ 'No manager' | t }}</mat-option>
            @for (mgr of data.managers; track mgr.id) {
              <mat-option [value]="mgr.username">{{ mgr.username }} ({{ mgr.firstName }} {{ mgr.lastName }})</mat-option>
            }
          </mat-select>
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Cancel' | t }}</button>
      <button mat-flat-button type="submit" form="reassign-manager-form">{{ 'Save' | t }}</button>
    </mat-dialog-actions>
  `
})
export class ReassignManagerDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly dialogRef = inject(MatDialogRef<ReassignManagerDialogComponent, string | null>);
  readonly data = inject<ReassignManagerDialogData>(MAT_DIALOG_DATA);

  readonly form = this.fb.nonNullable.group({
    managerUsername: [this.data.user.managerUsername ?? '']
  });

  save(): void {
    const val = this.form.controls.managerUsername.value.trim();
    this.dialogRef.close(val || '');
  }
}

/** Closes with the username of the manager who takes over the team, '' for nobody, or nothing when HR changed their mind. */
@Component({
  selector: 'app-deactivate-user-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatSelectModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Deactivate {name}?' | t: { name: data.user.username } }}</h2>
    <mat-dialog-content>
      <p>{{ 'They are signed out at once and cannot sign in any more.' | t }}</p>
      @if (data.user.role !== 'HRAdmin') {
        <p>{{ 'Their waiting leave requests are cancelled. Approved leave stays.' | t }}</p>
      }
      @if (data.user.role === 'Manager') {
        <p>{{ 'Their delegations end. Somebody has to take over their team, if they have one.' | t }}</p>
        <form class="dialog-form" [formGroup]="form" id="deactivate-user-form" (ngSubmit)="confirm()">
          <mat-form-field appearance="outline">
            <mat-label>{{ 'Who takes over the team' | t }}</mat-label>
            <mat-select formControlName="replacement">
              <mat-option value="">{{ 'Nobody: there is no team' | t }}</mat-option>
              @for (mgr of data.managers; track mgr.id) {
                <mat-option [value]="mgr.username">{{ mgr.username }} ({{ mgr.firstName }} {{ mgr.lastName }})</mat-option>
              }
            </mat-select>
          </mat-form-field>
        </form>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Cancel' | t }}</button>
      <button mat-flat-button class="danger" (click)="confirm()">{{ 'Deactivate' | t }}</button>
    </mat-dialog-actions>
  `
})
export class DeactivateUserDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly dialogRef = inject(MatDialogRef<DeactivateUserDialogComponent, string>);
  readonly data = inject<ReassignManagerDialogData>(MAT_DIALOG_DATA);
  readonly form = this.fb.nonNullable.group({ replacement: [''] });

  confirm(): void {
    this.dialogRef.close(this.form.controls.replacement.value);
  }
}

export interface EditProfileResult {
  firstName: string;
  lastName: string;
  department: string;
  /** Null when the work began with the account. */
  employedSince: string | null;
}

@Component({
  selector: 'app-edit-profile-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Profile of {name}' | t: { name: user.username } }}</h2>
    <mat-dialog-content>
      <form class="dialog-form" [formGroup]="form" id="edit-profile-form" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'First name' | t }}</mat-label>
          <input matInput maxlength="100" formControlName="firstName" />
          <mat-error>{{ 'This is needed' | t }}</mat-error>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Last name' | t }}</mat-label>
          <input matInput maxlength="100" formControlName="lastName" />
          <mat-error>{{ 'This is needed' | t }}</mat-error>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Department' | t }}</mat-label>
          @if (departments().length > 0) {
            <mat-select formControlName="department">
              @for (department of departments(); track department.id) {
                <mat-option [value]="department.name">{{ department.name }}</mat-option>
              }
            </mat-select>
          } @else {
            <input matInput maxlength="100" formControlName="department" />
          }
          <mat-error>{{ 'This is needed' | t }}</mat-error>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'First day of work' | t }}</mat-label>
          <input matInput type="date" formControlName="employedSince" />
          <mat-hint>{{ 'For the years of service. Empty for the day of the account.' | t }}</mat-hint>
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Cancel' | t }}</button>
      <button mat-flat-button type="submit" form="edit-profile-form">{{ 'Save' | t }}</button>
    </mat-dialog-actions>
  `
})
export class EditProfileDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly dialogRef = inject(MatDialogRef<EditProfileDialogComponent, EditProfileResult>);
  readonly user = inject<AdminUser>(MAT_DIALOG_DATA);
  readonly departments = inject(DepartmentStore).departments;

  // The pattern refuses spaces alone
  readonly form = this.fb.nonNullable.group({
    firstName: [this.user.firstName ?? '', [Validators.required, Validators.pattern(/\S/)]],
    lastName: [this.user.lastName ?? '', [Validators.required, Validators.pattern(/\S/)]],
    department: [this.user.department ?? '', [Validators.required, Validators.pattern(/\S/)]],
    employedSince: [this.user.employedSince ?? '']
  });

  save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { firstName, lastName, department, employedSince } = this.form.getRawValue();
    this.dialogRef.close({
      firstName: firstName.trim(), lastName: lastName.trim(), department: department.trim(), employedSince: employedSince || null
    });
  }
}

export interface AdjustBalanceResult {
  annualLeaveBalance: number;
  sickLeaveBalance: number;
  /** Of the leave types that HR added, by name. */
  otherLeaveBalances: Record<string, number>;
}

@Component({
  selector: 'app-adjust-balance-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule, LeaveTypeNamePipe, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Adjust balances for {name}' | t: { name: user.username } }}</h2>
    <mat-dialog-content>
      <form class="dialog-form" [formGroup]="form" id="adjust-balance-form" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Annual leave days' | t }}</mat-label>
          <input matInput type="number" min="0" max="365" step="0.5" formControlName="annualLeaveBalance" />
          <mat-error>{{ '0 to 365 (in 0.5-day steps)' | t }}</mat-error>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Sick leave days' | t }}</mat-label>
          <input matInput type="number" min="0" max="365" step="0.5" formControlName="sickLeaveBalance" />
          <mat-error>{{ '0 to 365 (in 0.5-day steps)' | t }}</mat-error>
        </mat-form-field>
        <ng-container formGroupName="otherLeaveBalances">
          @for (type of others; track type.name) {
            <mat-form-field appearance="outline">
              <mat-label>{{ '{type} days' | t: { type: (type.name | leaveType) } }}</mat-label>
              <input matInput type="number" min="0" max="365" step="0.5" [formControlName]="type.name" />
              <mat-error>{{ '0 to 365 (in 0.5-day steps)' | t }}</mat-error>
            </mat-form-field>
          }
        </ng-container>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Cancel' | t }}</button>
      <button mat-flat-button type="submit" form="adjust-balance-form">{{ 'Save' | t }}</button>
    </mat-dialog-actions>
  `
})
export class AdjustBalanceDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly dialogRef = inject(MatDialogRef<AdjustBalanceDialogComponent, AdjustBalanceResult>);
  readonly user = inject<AdminUser>(MAT_DIALOG_DATA);
  readonly others = inject(LeaveTypeStore).withOwnBalance();

  readonly form = this.fb.nonNullable.group({
    annualLeaveBalance: [this.user.annualLeaveBalance ?? 10, [Validators.required, Validators.min(0), Validators.max(365)]],
    sickLeaveBalance: [this.user.sickLeaveBalance ?? 5, [Validators.required, Validators.min(0), Validators.max(365)]],
    otherLeaveBalances: this.fb.nonNullable.record(Object.fromEntries(this.others.map((type) => [
      type.name,
      this.fb.nonNullable.control(
        this.user.otherLeaveBalances?.[type.name] ?? type.defaultDays ?? 0,
        [Validators.required, Validators.min(0), Validators.max(365)])
    ])))
  });

  save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.dialogRef.close(this.form.getRawValue());
  }
}

@Component({
  selector: 'app-reset-password-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Reset password for {name}' | t: { name: user.username } }}</h2>
    <mat-dialog-content>
      <form class="dialog-form" [formGroup]="form" id="reset-password-form" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Temporary password' | t }}</mat-label>
          <input matInput type="password" formControlName="newPassword" autocomplete="new-password" />
          <mat-hint>{{ 'At least 8 characters. Active sessions will be revoked.' | t }}</mat-hint>
          <mat-error>{{ 'Enter at least 8 characters' | t }}</mat-error>
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Cancel' | t }}</button>
      <button mat-flat-button class="danger" type="submit" form="reset-password-form">{{ 'Reset password' | t }}</button>
    </mat-dialog-actions>
  `
})
export class ResetPasswordDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly dialogRef = inject(MatDialogRef<ResetPasswordDialogComponent, string>);
  readonly user = inject<AdminUser>(MAT_DIALOG_DATA);

  readonly form = this.fb.nonNullable.group({
    newPassword: ['', [Validators.required, Validators.minLength(8)]]
  });

  save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.dialogRef.close(this.form.controls.newPassword.value);
  }
}
