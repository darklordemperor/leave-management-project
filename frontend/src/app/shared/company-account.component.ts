import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { OPEN_EXTERNAL_PAGE } from '../core/external-page';
import { I18nStore } from '../core/i18n.store';
import { ApiResponse, CompanyAccount, CompanySignIn } from '../core/models';
import { TranslatePipe } from './translate.pipe';

const URL = `${API_BASE_URL}/api/auth/company`;

/** Connects the own user with a company account, inside of the account settings. Empty when that is not set up. */
@Component({
  selector: 'app-company-account',
  imports: [ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, TranslatePipe],
  template: `
    @if (provider(); as name) {
      <h3>{{ 'Company account' | t }}</h3>
      @if (account(); as linked) {
        <p>{{ 'You can sign in with {name}: {email}' | t: { name, email: linked.email ?? '-' } }}</p>
        <button mat-stroked-button class="danger" type="button" [disabled]="busy()" (click)="disconnect()">{{ 'Disconnect' | t }}</button>
      } @else {
        <p>{{ 'Connect {name} to sign in without your password. A new password disconnects it.' | t: { name } }}</p>
        <form [formGroup]="form" (ngSubmit)="connect()">
          <mat-form-field appearance="outline">
            <mat-label>{{ 'Current password' | t }}</mat-label>
            <input matInput type="password" formControlName="currentPassword" autocomplete="current-password" />
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="busy()">{{ 'Connect {name}' | t: { name } }}</button>
        </form>
      }
      @if (error(); as message) {
        <p class="form-error" role="alert">{{ message }}</p>
      }
    }
  `,
  styles: `
    h3 {
      margin: 0 0 8px;
      font-size: 1rem;
    }

    form {
      display: grid;
      gap: 12px;
    }
  `
})
export class CompanyAccountComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly openPage = inject(OPEN_EXTERNAL_PAGE);

  /** Its name, or null when nobody can sign in that way. */
  readonly provider = signal<string | null>(null);
  readonly account = signal<CompanyAccount | null>(null);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly form = inject(FormBuilder).nonNullable.group({ currentPassword: ['', Validators.required] });

  async ngOnInit(): Promise<void> {
    try {
      const { data } = await firstValueFrom(this.http.get<ApiResponse<CompanySignIn>>(URL));
      if (data?.isEnabled) {
        this.account.set((await firstValueFrom(this.http.get<ApiResponse<CompanyAccount>>(`${URL}/link`))).data);
        this.provider.set(data.name);
      }
    } catch {
      // The rest of the settings works without it
    }
  }

  connect(): Promise<void> {
    return this.run(async () => {
      if (this.form.invalid) {
        return;
      }

      const { data } = await firstValueFrom(this.http.post<ApiResponse<{ url: string }>>(`${URL}/link`, this.form.getRawValue()));
      if (data) {
        this.openPage(data.url);
      }
    });
  }

  disconnect(): Promise<void> {
    return this.run(async () => {
      await firstValueFrom(this.http.delete(`${URL}/link`));
      this.account.set(null);
    });
  }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await work();
    } catch (error) {
      this.error.set(this.i18n.apiError(error, 'Something went wrong'));
    } finally {
      this.busy.set(false);
    }
  }
}
