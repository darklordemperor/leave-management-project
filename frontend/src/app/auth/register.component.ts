import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { AuthStore } from '../core/auth.store';
import { Text } from '../core/i18n.store';
import { UserRole } from '../core/models';
import { NotificationStore } from '../core/notification.store';
import { focusFirstError } from '../shared/focus-first-error';
import { authErrorMessage } from './auth-error';
import { TranslatePipe } from '../shared/translate.pipe';

@Component({
  selector: 'app-register',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatInputModule, MatSelectModule, TranslatePipe],
  template: `
    <section class="auth-page">
      <mat-card>
        <mat-card-header>
          <h1 mat-card-title>{{ 'Create account' | t }}</h1>
        </mat-card-header>
        <mat-card-content>
          <form [formGroup]="form" (ngSubmit)="submit($event)">
            <div class="field-pairs">
              <mat-form-field appearance="outline">
                <mat-label>{{ 'First name' | t }}</mat-label>
                <input matInput formControlName="firstName" autocomplete="given-name" />
                <mat-error>{{ 'Enter your first name' | t }}</mat-error>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Last name' | t }}</mat-label>
                <input matInput formControlName="lastName" autocomplete="family-name" />
                <mat-error>{{ 'Enter your last name' | t }}</mat-error>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Username' | t }}</mat-label>
                <input matInput formControlName="username" autocomplete="username" autocapitalize="none" spellcheck="false" />
                <mat-error>{{ 'Choose a username' | t }}</mat-error>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Password' | t }}</mat-label>
                <input matInput type="password" formControlName="password" autocomplete="new-password" />
                <mat-hint>{{ 'At least 8 characters, and not easy to guess' | t }}</mat-hint>
                <mat-error>{{ 'Enter at least 8 characters' | t }}</mat-error>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Role' | t }}</mat-label>
                <mat-select formControlName="role">
                  <mat-option value="Employee">{{ 'Employee' | t }}</mat-option>
                  <mat-option value="Manager">{{ 'Manager' | t }}</mat-option>
                  <mat-option value="HRAdmin">{{ 'HRAdmin' | t }}</mat-option>
                </mat-select>
              </mat-form-field>
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Department' | t }}</mat-label>
                <input matInput formControlName="department" autocomplete="off" />
                <mat-error>{{ 'Enter your department' | t }}</mat-error>
              </mat-form-field>
              @if (form.controls.role.value === 'Employee') {
                <mat-form-field appearance="outline">
                  <mat-label>{{ 'Manager username' | t }}</mat-label>
                  <input matInput formControlName="managerUsername" autocomplete="off" autocapitalize="none" spellcheck="false" />
                  <mat-hint>{{ 'Optional. Approves your leave.' | t }}</mat-hint>
                </mat-form-field>
              }
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Invitation code' | t }}</mat-label>
                <input matInput formControlName="registerKey" autocomplete="off" />
                <mat-hint>{{ 'Single-use code issued by HR admin.' | t }}</mat-hint>
                <mat-error>{{ 'Enter the invitation code' | t }}</mat-error>
              </mat-form-field>
            </div>
            @if (error(); as message) {
              <p class="form-error" role="alert">{{ message | t }}</p>
            }
            <button mat-flat-button type="submit" [disabled]="loading()">{{ (loading() ? 'Creating your account…' : 'Create account') | t }}</button>
            <a mat-button routerLink="/auth/login">{{ 'Back to sign in' | t }}</a>
          </form>
        </mat-card-content>
      </mat-card>
    </section>
  `
})
export class RegisterComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authStore = inject(AuthStore);
  private readonly notificationStore = inject(NotificationStore);
  private readonly router = inject(Router);

  readonly loading = signal(false);
  readonly error = signal<Text | null>(null);
  readonly form = this.fb.nonNullable.group({
    username: ['', Validators.required],
    password: ['', [Validators.required, Validators.minLength(8)]],
    registerKey: ['', Validators.required],
    role: ['Employee' as UserRole, Validators.required],
    firstName: ['', Validators.required],
    lastName: ['', Validators.required],
    department: ['', Validators.required],
    managerUsername: ['']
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
      await this.authStore.register(this.form.getRawValue());
      void this.notificationStore.start();
      await this.router.navigateByUrl('/dashboard');
    } catch (error) {
      this.error.set(authErrorMessage(error, 'Registration failed'));
    } finally {
      this.loading.set(false);
    }
  }
}
