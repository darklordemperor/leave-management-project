import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { AuthStore } from '../core/auth.store';
import { ApiResponse, NotificationPreference, SummaryEmail } from '../core/models';
import { NotificationStore } from '../core/notification.store';
import { PushStore } from '../core/push.store';
import { CompanyAccountComponent } from './company-account.component';
import { PushSettingsComponent } from './push-settings.component';
import { saveBlob } from './save-blob';
import { SignedInDevicesComponent } from './signed-in-devices.component';
import { TranslatePipe } from './translate.pipe';
import { TwoFactorSettingsComponent } from './two-factor-settings.component';

@Component({
  selector: 'app-account-settings-dialog',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCheckboxModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    CompanyAccountComponent,
    PushSettingsComponent,
    SignedInDevicesComponent,
    TranslatePipe,
    TwoFactorSettingsComponent
  ],
  template: `
    <h2 mat-dialog-title>{{ 'Account settings' | t }}</h2>
    <mat-dialog-content class="settings-body">
      <section>
        <h3>{{ 'Email notifications' | t }}</h3>
        <form [formGroup]="prefForm" (ngSubmit)="savePreferences()">
          <mat-checkbox formControlName="emailEnabled">{{ 'Send email on leave decisions and expirations' | t }}</mat-checkbox>
          <mat-form-field appearance="outline">
            <mat-label>{{ 'Email address' | t }}</mat-label>
            <input matInput type="email" formControlName="emailAddress" />
            <mat-hint>{{ 'Also gets a link when you forget your password.' | t }}</mat-hint>
          </mat-form-field>
          @if (emailChanged()) {
            <mat-form-field appearance="outline">
              <mat-label>{{ 'Current password' | t }}</mat-label>
              <input matInput type="password" formControlName="currentPassword" autocomplete="current-password" />
              <mat-hint>{{ 'Needed to change the email address.' | t }}</mat-hint>
            </mat-form-field>
          }
          <mat-form-field appearance="outline">
            <mat-label>{{ 'Email language' | t }}</mat-label>
            <mat-select formControlName="language">
              <mat-option value="en">{{ 'English' | t }}</mat-option>
              <mat-option value="th">{{ 'Thai' | t }}</mat-option>
            </mat-select>
          </mat-form-field>
          @if (canGetSummary()) {
            <mat-form-field appearance="outline">
              <mat-label>{{ 'Summary email' | t }}</mat-label>
              <mat-select formControlName="summaryEmail">
                <mat-option value="Off">{{ 'None' | t }}</mat-option>
                <mat-option value="Daily">{{ 'Every working day' | t }}</mat-option>
                <mat-option value="Weekly">{{ 'Every Monday' | t }}</mat-option>
              </mat-select>
              <mat-hint>{{ 'What waits for you and who is away. Needs a confirmed address.' | t }}</mat-hint>
            </mat-form-field>
          }
          @if (prefFailed()) {
            <p class="form-error" role="alert">{{ 'This could not be loaded.' | t }}</p>
          }
          <button mat-flat-button type="submit" [disabled]="savingPref() || prefForm.disabled">{{ 'Save preferences' | t }}</button>
        </form>
        @if (savedEmail() && !emailChanged()) {
          @if (emailConfirmed()) {
            <p>{{ 'Email address confirmed' | t }}</p>
          } @else {
            <form class="confirm" [formGroup]="codeForm" (ngSubmit)="confirmEmail()">
              <p>{{ 'Confirm this address with the code from the email. Until then it gets no link when you forget your password.' | t }}</p>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Code from the email' | t }}</mat-label>
                <input matInput formControlName="code" inputmode="numeric" maxlength="6" autocomplete="one-time-code" />
              </mat-form-field>
              <button mat-flat-button type="submit">{{ 'Confirm address' | t }}</button>
              <button mat-button type="button" (click)="sendEmailCode()">{{ 'Send another code' | t }}</button>
            </form>
          }
        }
      </section>

      <section class="optional">
        <app-push-settings />
      </section>

      <section>
        <h3>{{ 'Change password' | t }}</h3>
        <form [formGroup]="pwForm" (ngSubmit)="changePassword()">
          <mat-form-field appearance="outline">
            <mat-label>{{ 'Current password' | t }}</mat-label>
            <input matInput type="password" formControlName="currentPassword" autocomplete="current-password" />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>{{ 'New password' | t }}</mat-label>
            <input matInput type="password" formControlName="newPassword" autocomplete="new-password" />
            <mat-hint>{{ 'At least 8 characters. Signs out all devices.' | t }}</mat-hint>
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="savingPw()">{{ 'Change password' | t }}</button>
        </form>
      </section>

      <section>
        <app-two-factor-settings />
      </section>

      <section class="optional">
        <app-company-account />
      </section>

      <section>
        <h3>{{ 'Signed-in devices' | t }}</h3>
        <app-signed-in-devices />
        <button mat-stroked-button class="danger" (click)="logoutAll()">{{ 'Log out all devices' | t }}</button>
      </section>

      <section>
        <h3>{{ 'My data' | t }}</h3>
        <p>{{ 'A ZIP file with your profile, leave, balance history, overtime, comments, and files.' | t }}</p>
        <button mat-stroked-button [disabled]="downloading()" (click)="downloadMyData()">{{ 'Download my data' | t }}</button>
      </section>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Close' | t }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    .settings-body {
      display: grid;
      gap: 20px;
      min-width: 360px;
    }

    /* Without a company sign-in, or a key for push messages, there is nothing in it */
    .optional:has(> :empty) {
      display: none;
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
  private readonly i18n = inject(I18nStore);
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly snackBar = inject(MatSnackBar);
  private readonly authStore = inject(AuthStore);
  private readonly notificationStore = inject(NotificationStore);
  private readonly push = inject(PushStore);
  private readonly dialogRef = inject(MatDialogRef<AccountSettingsDialogComponent>);

  readonly savingPref = signal(false);
  readonly savingPw = signal(false);
  readonly downloading = signal(false);
  readonly prefFailed = signal(false);
  /** Only who decides about leave. */
  readonly canGetSummary = computed(() => ['Manager', 'HRAdmin'].includes(this.authStore.role() ?? ''));

  readonly prefForm = this.fb.nonNullable.group({
    emailEnabled: [false],
    emailAddress: [''],
    language: ['en' as 'en' | 'th'],
    summaryEmail: ['Off' as SummaryEmail],
    currentPassword: ['']
  });
  readonly savedEmail = signal('');
  readonly emailConfirmed = signal(false);
  readonly codeForm = this.fb.nonNullable.group({ code: [''] });
  private readonly typedEmail = toSignal(this.prefForm.controls.emailAddress.valueChanges, { initialValue: '' });
  /** The API then wants the password, because links to reset it go to this address. */
  readonly emailChanged = computed(() => this.typedEmail().trim() !== this.savedEmail());

  readonly pwForm = this.fb.nonNullable.group({
    currentPassword: ['', Validators.required],
    newPassword: ['', [Validators.required, Validators.minLength(8)]]
  });

  async ngOnInit(): Promise<void> {
    // The answer would take the place of what somebody types before it
    this.prefForm.disable();
    try {
      const res = await firstValueFrom(
        this.http.get<ApiResponse<NotificationPreference>>(`${API_BASE_URL}/api/notifications/preferences`)
      );
      if (res.data) {
        this.savedEmail.set(res.data.emailAddress ?? '');
        this.emailConfirmed.set(res.data.emailConfirmed ?? false);
        this.prefForm.patchValue({
          emailEnabled: res.data.emailEnabled,
          emailAddress: res.data.emailAddress ?? '',
          language: res.data.language === 'th' ? 'th' : 'en',
          summaryEmail: res.data.summaryEmail ?? 'Off'
        });
      }
      this.prefForm.enable();
    } catch {
      // Saving now would replace settings that nobody saw
      this.prefFailed.set(true);
    }
  }

  async savePreferences(): Promise<void> {
    this.savingPref.set(true);
    try {
      const val = this.prefForm.getRawValue();
      const saved = await firstValueFrom(
        this.http.put<ApiResponse<NotificationPreference>>(`${API_BASE_URL}/api/notifications/preferences`, {
          emailEnabled: val.emailEnabled,
          emailAddress: val.emailAddress.trim() || null,
          language: val.language,
          summaryEmail: val.summaryEmail,
          currentPassword: this.emailChanged() ? val.currentPassword : null
        })
      );
      this.savedEmail.set(val.emailAddress.trim());
      this.emailConfirmed.set(saved.data?.emailConfirmed ?? false);
      this.prefForm.controls.currentPassword.reset();
      this.snackBar.open(this.i18n.t('Notification preferences saved'), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      const msg = error instanceof HttpErrorResponse && error.error?.message
        ? this.i18n.fromApi(error.error.message)
        : this.i18n.t('Failed to save preferences');
      this.snackBar.open(msg, this.i18n.t('Close'), { duration: 3000 });
    } finally {
      this.savingPref.set(false);
    }
  }

  async confirmEmail(): Promise<void> {
    try {
      await firstValueFrom(
        this.http.post(`${API_BASE_URL}/api/notifications/preferences/confirm-email`, this.codeForm.getRawValue())
      );
      this.emailConfirmed.set(true);
      this.codeForm.reset();
    } catch (error) {
      this.showError(error);
    }
  }

  async sendEmailCode(): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/notifications/preferences/email-code`, null));
      this.snackBar.open(this.i18n.t('A code is on its way'), this.i18n.t('Close'), { duration: 3000 });
    } catch (error) {
      this.showError(error);
    }
  }

  private showError(error: unknown): void {
    const message = error instanceof HttpErrorResponse && error.error?.message
      ? this.i18n.fromApi(error.error.message)
      : this.i18n.t('Something went wrong');
    this.snackBar.open(message, this.i18n.t('Close'), { duration: 3000 });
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
      this.snackBar.open(this.i18n.t('Password changed. Please sign in again.'), this.i18n.t('Close'), { duration: 3500 });
      this.dialogRef.close();
      await this.notificationStore.disconnect();
      await this.push.turnOff().catch(() => undefined);
      await this.authStore.logout();
    } catch (error) {
      const msg = error instanceof HttpErrorResponse && error.error?.message
        ? this.i18n.fromApi(error.error.message)
        : this.i18n.t('Password change failed');
      this.snackBar.open(msg, this.i18n.t('Close'), { duration: 3000 });
    } finally {
      this.savingPw.set(false);
    }
  }

  async downloadMyData(): Promise<void> {
    this.downloading.set(true);
    try {
      saveBlob(await firstValueFrom(this.http.get(`${API_BASE_URL}/api/my-data`, { responseType: 'blob' })), 'my-leave-data.zip');
    } catch {
      this.snackBar.open(this.i18n.t('The file could not be downloaded'), this.i18n.t('Close'), { duration: 3000 });
    } finally {
      this.downloading.set(false);
    }
  }

  async logoutAll(): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/auth/logout-all`, null));
      this.dialogRef.close();
      await this.notificationStore.disconnect();
      await this.push.turnOff().catch(() => undefined);
      await this.authStore.logout();
    } catch {
      this.snackBar.open(this.i18n.t('Failed to log out all devices'), this.i18n.t('Close'), { duration: 2500 });
    }
  }
}
