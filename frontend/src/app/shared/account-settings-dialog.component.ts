import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { AuthStore } from '../core/auth.store';
import { ApiResponse, NotificationPreference } from '../core/models';
import { NotificationStore } from '../core/notification.store';

@Component({
  selector: 'app-account-settings-dialog',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule
  ],
  template: `
    <h2 mat-dialog-title>Account settings</h2>
    <mat-dialog-content class="settings-body">
      <section>
        <h3>Email notifications</h3>
        <form [formGroup]="prefForm" (ngSubmit)="savePreferences()">
          <mat-checkbox formControlName="emailEnabled">Send email on leave decisions and expirations</mat-checkbox>
          <mat-form-field appearance="outline">
            <mat-label>Email address</mat-label>
            <input matInput type="email" formControlName="emailAddress" />
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="savingPref()">Save preferences</button>
        </form>
      </section>

      <section>
        <h3>Change password</h3>
        <form [formGroup]="pwForm" (ngSubmit)="changePassword()">
          <mat-form-field appearance="outline">
            <mat-label>Current password</mat-label>
            <input matInput type="password" formControlName="currentPassword" autocomplete="current-password" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>New password</mat-label>
            <input matInput type="password" formControlName="newPassword" autocomplete="new-password" />
            <mat-hint>At least 8 characters. Signs out all devices.</mat-hint>
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="savingPw()">Change password</button>
        </form>
      </section>

      <section>
        <h3>Sessions</h3>
        <button mat-stroked-button class="danger" (click)="logoutAll()">Log out all devices</button>
      </section>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Close</button>
    </mat-dialog-actions>
  `,
  styles: `
    .settings-body {
      display: grid;
      gap: 20px;
      min-width: 360px;
    }

    h3 {
      margin: 0 0 8px;
      font-size: 1rem;
    }

    form {
      display: grid;
      gap: 10px;
    }
  `
})
export class AccountSettingsDialogComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly snackBar = inject(MatSnackBar);
  private readonly authStore = inject(AuthStore);
  private readonly notificationStore = inject(NotificationStore);
  private readonly dialogRef = inject(MatDialogRef<AccountSettingsDialogComponent>);

  readonly savingPref = signal(false);
  readonly savingPw = signal(false);

  readonly prefForm = this.fb.nonNullable.group({
    emailEnabled: [false],
    emailAddress: ['']
  });

  readonly pwForm = this.fb.nonNullable.group({
    currentPassword: ['', Validators.required],
    newPassword: ['', [Validators.required, Validators.minLength(8)]]
  });

  async ngOnInit(): Promise<void> {
    try {
      const res = await firstValueFrom(
        this.http.get<ApiResponse<NotificationPreference>>(`${API_BASE_URL}/api/notifications/preferences`)
      );
      if (res.data) {
        this.prefForm.patchValue({
          emailEnabled: res.data.emailEnabled,
          emailAddress: res.data.emailAddress ?? ''
        });
      }
    } catch {
      // Ignore initial load error
    }
  }

  async savePreferences(): Promise<void> {
    this.savingPref.set(true);
    try {
      const val = this.prefForm.getRawValue();
      await firstValueFrom(
        this.http.put(`${API_BASE_URL}/api/notifications/preferences`, {
          emailEnabled: val.emailEnabled,
          emailAddress: val.emailAddress.trim() || null
        })
      );
      this.snackBar.open('Notification preferences saved', 'Close', { duration: 2500 });
    } catch (error) {
      const msg = error instanceof HttpErrorResponse && error.error?.message ? error.error.message : 'Failed to save preferences';
      this.snackBar.open(msg, 'Close', { duration: 3000 });
    } finally {
      this.savingPref.set(false);
    }
  }

  async changePassword(): Promise<void> {
    if (this.pwForm.invalid) {
      this.pwForm.markAllAsTouched();
      return;
    }

    this.savingPw.set(true);
    try {
      await firstValueFrom(
        this.http.post(`${API_BASE_URL}/api/auth/change-password`, this.pwForm.getRawValue())
      );
      this.snackBar.open('Password changed. Please sign in again.', 'Close', { duration: 3500 });
      this.dialogRef.close();
      await this.notificationStore.disconnect();
      await this.authStore.logout();
    } catch (error) {
      const msg = error instanceof HttpErrorResponse && error.error?.message ? error.error.message : 'Password change failed';
      this.snackBar.open(msg, 'Close', { duration: 3000 });
    } finally {
      this.savingPw.set(false);
    }
  }

  async logoutAll(): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/auth/logout-all`, null));
      this.dialogRef.close();
      await this.notificationStore.disconnect();
      await this.authStore.logout();
    } catch {
      this.snackBar.open('Failed to log out all devices', 'Close', { duration: 2500 });
    }
  }
}
