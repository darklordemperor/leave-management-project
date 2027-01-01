import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Router, RouterLink } from '@angular/router';
import { AuthStore } from '../core/auth.store';
import { Text } from '../core/i18n.store';
import { NotificationStore } from '../core/notification.store';
import { focusFirstError } from '../shared/focus-first-error';
import { authErrorMessage } from './auth-error';
import { TranslatePipe } from '../shared/translate.pipe';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatInputModule, TranslatePipe],
  template: `
    <section class="auth-page">
      <mat-card>
        <mat-card-header>
          <h1 mat-card-title>{{ 'Sign in' | t }}</h1>
        </mat-card-header>
        <mat-card-content>
          <form [formGroup]="form" (ngSubmit)="submit($event)">
            <mat-form-field appearance="outline">
              <mat-label>{{ 'Username' | t }}</mat-label>
              <input matInput formControlName="username" autocomplete="username" autocapitalize="none" spellcheck="false" />
              <mat-error>{{ 'Enter your username' | t }}</mat-error>
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label>{{ 'Password' | t }}</mat-label>
              <input matInput type="password" formControlName="password" autocomplete="current-password" />
              <mat-error>{{ 'Enter your password' | t }}</mat-error>
            </mat-form-field>
            @if (error(); as message) {
              <p class="form-error" role="alert">{{ message | t }}</p>
            }
            <button mat-flat-button type="submit" [disabled]="loading()">{{ (loading() ? 'Signing in…' : 'Sign in') | t }}</button>
            <a mat-button routerLink="/auth/forgot-password">{{ 'Forgot password?' | t }}</a>
            <a mat-button routerLink="/auth/register">{{ 'Create account' | t }}</a>
          </form>
        </mat-card-content>
      </mat-card>
    </section>
  `
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authStore = inject(AuthStore);
  private readonly notificationStore = inject(NotificationStore);
  private readonly router = inject(Router);

  readonly loading = signal(false);
  readonly error = signal<Text | null>(null);
  readonly form = this.fb.nonNullable.group({
    username: ['', Validators.required],
    password: ['', Validators.required]
  });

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
      await this.authStore.login(this.form.controls.username.value, this.form.controls.password.value);
      void this.notificationStore.start();
      await this.router.navigateByUrl('/dashboard');
    } catch (error) {
      this.error.set(authErrorMessage(error, 'Invalid username or password'));
    } finally {
      this.loading.set(false);
    }
  }
}
