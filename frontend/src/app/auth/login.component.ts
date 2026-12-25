import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Router, RouterLink } from '@angular/router';
import { AuthStore } from '../core/auth.store';
import { NotificationStore } from '../core/notification.store';
import { focusFirstError } from '../shared/focus-first-error';
import { authErrorMessage } from './auth-error';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatInputModule],
  template: `
    <section class="auth-page">
      <mat-card>
        <mat-card-header>
          <h1 mat-card-title>Sign in</h1>
        </mat-card-header>
        <mat-card-content>
          <form [formGroup]="form" (ngSubmit)="submit($event)">
            <mat-form-field appearance="outline">
              <mat-label>Username</mat-label>
              <input matInput formControlName="username" autocomplete="username" autocapitalize="none" spellcheck="false" />
              <mat-error>Enter your username</mat-error>
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label>Password</mat-label>
              <input matInput type="password" formControlName="password" autocomplete="current-password" />
              <mat-error>Enter your password</mat-error>
            </mat-form-field>
            @if (error()) {
              <p class="form-error" role="alert">{{ error() }}</p>
            }
            <button mat-flat-button type="submit" [disabled]="loading()">{{ loading() ? 'Signing in…' : 'Sign in' }}</button>
            <a mat-button routerLink="/auth/register">Create account</a>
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
  readonly error = signal<string | null>(null);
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
