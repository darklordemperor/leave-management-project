import { HttpClient } from '@angular/common/http';
import { Component, inject, signal, viewChild } from '@angular/core';
import { FormBuilder, FormGroupDirective, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { AuthStore } from '../core/auth.store';
import { Text } from '../core/i18n.store';
import { ApiResponse, InvitationCheck, UserRole } from '../core/models';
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
            @if (invitation(); as invited) {
              <p role="status">
                @if (invited.name) {
                  {{ 'This invitation is for {name}.' | t: { name: invited.name } }}
                }
                {{ 'You join as: {role}' | t: { role: (invited.role | t) } }}
              </p>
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
                  <mat-label>{{ 'Department' | t }}</mat-label>
                  @if (invited.departments.length > 0) {
                    <mat-select formControlName="department">
                      @for (department of invited.departments; track department) {
                        <mat-option [value]="department">{{ department }}</mat-option>
                      }
                    </mat-select>
                  } @else {
                    <input matInput formControlName="department" autocomplete="off" />
                  }
                  <mat-error>{{ 'Enter your department' | t }}</mat-error>
                </mat-form-field>
                @if (invited.role === 'Employee' && !invited.hasManager) {
                  <mat-form-field appearance="outline">
                    <mat-label>{{ 'Manager username' | t }}</mat-label>
                    <input matInput formControlName="managerUsername" autocomplete="off" autocapitalize="none" spellcheck="false" />
                    <mat-hint>{{ 'Optional. Approves your leave.' | t }}</mat-hint>
                  </mat-form-field>
                }
              </div>
            } @else {
              <mat-form-field appearance="outline">
                <mat-label>{{ 'Invitation code' | t }}</mat-label>
                <input matInput formControlName="registerKey" autocomplete="off" />
                <mat-hint>{{ 'Single-use code issued by HR admin.' | t }}</mat-hint>
                <mat-error>{{ 'Enter the invitation code' | t }}</mat-error>
              </mat-form-field>
            }
            @if (error(); as message) {
              <p class="form-error" role="alert">{{ message | t }}</p>
            }
            <button mat-flat-button type="submit" [disabled]="loading()">{{ (!invitation() ? 'Continue' : loading() ? 'Creating your account…' : 'Create account') | t }}</button>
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
  private readonly formDirective = viewChild.required(FormGroupDirective);
  private readonly http = inject(HttpClient);

  readonly loading = signal(false);
  readonly error = signal<Text | null>(null);
  /** What the code is for. Null until it was checked, and only then the rest of the form is there. */
  readonly invitation = signal<InvitationCheck | null>(null);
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

    if (!this.invitation()) {
      await this.checkCode(event);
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

  private async checkCode(event: Event): Promise<void> {
    const { registerKey, role } = this.form.controls;
    registerKey.setValue(registerKey.value.trim());
    if (registerKey.invalid) {
      focusFirstError(event);
      return;
    }

    this.loading.set(true);
    this.error.set(null);
    try {
      const { data } = await firstValueFrom(this.http.post<ApiResponse<InvitationCheck>>(
        `${API_BASE_URL}/api/auth/invitation`, { registerKey: registerKey.value }));
      if (data) {
        role.setValue(data.role);
        // The fields that come now were not there when the button was clicked
        this.formDirective().resetForm(this.form.getRawValue());
        this.invitation.set(data);
      }
    } catch (error) {
      this.error.set(authErrorMessage(error, 'This invitation code is wrong, used, or expired.'));
    } finally {
      this.loading.set(false);
    }
  }
}
