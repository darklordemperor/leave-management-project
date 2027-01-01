import { Location } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar } from '@angular/material/snack-bar';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore, Text } from '../core/i18n.store';
import { focusFirstError } from '../shared/focus-first-error';
import { TranslatePipe } from '../shared/translate.pipe';
import { authErrorMessage } from './auth-error';

/** Opened from the emailed link, which has the token after the #. */
@Component({
  selector: 'app-reset-password',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatInputModule, TranslatePipe],
  template: `
    <section class="auth-page">
      <mat-card>
        <mat-card-header>
          <h1 mat-card-title>{{ 'Choose a new password' | t }}</h1>
        </mat-card-header>
        <mat-card-content>
          @if (linkInvalid()) {
            <p class="form-error" role="alert">{{ 'This link is invalid or expired. Please ask for a new one.' | t }}</p>
            <a mat-flat-button routerLink="/auth/forgot-password">{{ 'Ask for a new link' | t }}</a>
          } @else {
            <form [formGroup]="form" (ngSubmit)="submit($event)">
              <mat-form-field appearance="outline">
                <mat-label>{{ 'New password' | t }}</mat-label>
                <input matInput type="password" formControlName="newPassword" autocomplete="new-password" />
                <mat-hint>{{ 'At least 8 characters. Signs out all devices.' | t }}</mat-hint>
                <mat-error>{{ 'Enter at least 8 characters' | t }}</mat-error>
              </mat-form-field>
              @if (error(); as message) {
                <p class="form-error" role="alert">{{ message | t }}</p>
              }
              <button mat-flat-button type="submit" [disabled]="loading()">{{ 'Change password' | t }}</button>
            </form>
          }
        </mat-card-content>
      </mat-card>
    </section>
  `
})
export class ResetPasswordComponent {
  private readonly fb = inject(FormBuilder);
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly router = inject(Router);
  private readonly snackBar = inject(MatSnackBar);
  private readonly token = new URLSearchParams(inject(ActivatedRoute).snapshot.fragment ?? '').get('token');

  readonly loading = signal(false);
  readonly linkInvalid = signal(!this.token);
  readonly error = signal<Text | null>(null);
  readonly form = this.fb.nonNullable.group({
    newPassword: ['', [Validators.required, Validators.minLength(8)]]
  });

  constructor() {
    // So the token does not stay in the address bar and the history
    inject(Location).replaceState('/auth/reset-password');
  }

  async submit(event: Event): Promise<void> {
    if (this.loading()) {
      return;
    }

    if (this.form.invalid) {
      focusFirstError(event);
      return;
    }

    this.loading.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/auth/reset-password`, {
        token: this.token,
        newPassword: this.form.controls.newPassword.value
      }));
      this.snackBar.open(this.i18n.t('Password changed. Please sign in again.'), this.i18n.t('Close'), { duration: 3500 });
      await this.router.navigateByUrl('/auth/login');
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.error?.code === 'INVALID_RESET_TOKEN') {
        this.linkInvalid.set(true);
      } else {
        this.error.set(authErrorMessage(error, 'Password change failed'));
      }
    } finally {
      this.loading.set(false);
    }
  }
}
