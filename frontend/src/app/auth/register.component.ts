import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { AuthStore } from '../core/auth.store';
import { NotificationStore } from '../core/notification.store';
import { authErrorMessage } from './auth-error';

@Component({
  selector: 'app-register',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatInputModule, MatSelectModule],
  template: `
    <section class="auth-page">
      <mat-card>
        <mat-card-header>
          <mat-card-title>Register</mat-card-title>
        </mat-card-header>
        <mat-card-content>
          <form [formGroup]="form" (ngSubmit)="submit()">
            <mat-form-field appearance="outline"><mat-label>Username</mat-label><input matInput formControlName="username" /></mat-form-field>
            <mat-form-field appearance="outline"><mat-label>Password</mat-label><input matInput type="password" formControlName="password" /></mat-form-field>
            <mat-form-field appearance="outline"><mat-label>Register key</mat-label><input matInput formControlName="registerKey" /></mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label>Role</mat-label>
              <mat-select formControlName="role">
                <mat-option value="Employee">Employee</mat-option>
                <mat-option value="Manager">Manager</mat-option>
              </mat-select>
            </mat-form-field>
            <mat-form-field appearance="outline"><mat-label>First name</mat-label><input matInput formControlName="firstName" /></mat-form-field>
            <mat-form-field appearance="outline"><mat-label>Last name</mat-label><input matInput formControlName="lastName" /></mat-form-field>
            <mat-form-field appearance="outline"><mat-label>Department</mat-label><input matInput formControlName="department" /></mat-form-field>
            @if (form.controls.role.value === 'Employee') {
              <mat-form-field appearance="outline">
                <mat-label>Manager username</mat-label>
                <input matInput formControlName="managerUsername" />
              </mat-form-field>
            }
            @if (error()) {
              <p class="form-error">{{ error() }}</p>
            }
            <button mat-flat-button color="primary" type="submit" [disabled]="form.invalid || loading()">Register</button>
            <a mat-button routerLink="/auth/login">Back to sign in</a>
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
  readonly error = signal<string | null>(null);
  readonly form = this.fb.nonNullable.group({
    username: ['', Validators.required],
    password: ['', Validators.required],
    registerKey: ['', Validators.required],
    role: ['Employee' as 'Employee' | 'Manager', Validators.required],
    firstName: ['', Validators.required],
    lastName: ['', Validators.required],
    department: ['', Validators.required],
    managerUsername: ['']
  });

  async submit(): Promise<void> {
    if (this.form.invalid || this.loading()) {
      return;
    }

    this.loading.set(true);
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
