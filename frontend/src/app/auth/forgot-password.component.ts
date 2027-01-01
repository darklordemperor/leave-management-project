import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { Text } from '../core/i18n.store';
import { focusFirstError } from '../shared/focus-first-error';
import { TranslatePipe } from '../shared/translate.pipe';
import { authErrorMessage } from './auth-error';

@Component({
  selector: 'app-forgot-password',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatInputModule, TranslatePipe],
  template: `
    <section class="auth-page">
      <mat-card>
        <mat-card-header>
          <h1 mat-card-title>{{ 'Forgot password' | t }}</h1>
        </mat-card-header>
        <mat-card-content>
          @if (sent()) {
            <p role="status">{{ 'If this account has an email address, a link is on its way. It works for 30 minutes.' | t }}</p>
            <p class="muted">{{ 'No email? Without an address in your account settings, only HR can reset your password.' | t }}</p>
            <a mat-button routerLink="/auth/login">{{ 'Back to sign in' | t }}</a>
          } @else {
            <form [formGroup]="form" (ngSubmit)="submit($event)">
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Username' | t }}</mat-label>
                <input matInput formControlName="username" autocomplete="username" autocapitalize="none" spellcheck="false" />
                <mat-error>{{ 'Enter your username' | t }}</mat-error>
              </mat-form-field>
              @if (error(); as message) {
                <p class="form-error" role="alert">{{ message | t }}</p>
              }
              <button mat-flat-button type="submit" [disabled]="loading()">{{ (loading() ? 'Sending…' : 'Email me a link') | t }}</button>
              <a mat-button routerLink="/auth/login">{{ 'Back to sign in' | t }}</a>
            </form>
          }
        </mat-card-content>
      </mat-card>
    </section>
  `
})
export class ForgotPasswordComponent {
  private readonly fb = inject(FormBuilder);
  private readonly http = inject(HttpClient);

  readonly loading = signal(false);
  readonly sent = signal(false);
  readonly error = signal<Text | null>(null);
  readonly form = this.fb.nonNullable.group({ username: ['', Validators.required] });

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
      await firstValueFrom(this.http.post(`${API_BASE_URL}/api/auth/forgot-password`, this.form.getRawValue()));
      this.sent.set(true);
    } catch (error) {
      this.error.set(authErrorMessage(error, 'Request failed'));
    } finally {
      this.loading.set(false);
    }
  }
}
