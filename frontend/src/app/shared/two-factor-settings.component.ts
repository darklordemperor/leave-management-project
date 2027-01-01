import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { encode } from 'uqr';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ApiResponse, TwoFactorSetup, TwoFactorStatus } from '../core/models';
import { TranslatePipe } from './translate.pipe';

const URL = `${API_BASE_URL}/api/auth/two-factor`;

/** Turns the second step at sign-in on and off, inside of the account settings. */
@Component({
  selector: 'app-two-factor-settings',
  imports: [ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, TranslatePipe],
  template: `
    <h3>{{ 'Two-step sign-in' | t }}</h3>
    @if (recoveryCodes(); as codes) {
      <p role="status">{{ 'Two-step sign-in is on. Keep these recovery codes in a safe place: each replaces one code of the app, and you will not see them again.' | t }}</p>
      <ul class="codes">
        @for (code of codes; track code) {
          <li><code>{{ code }}</code></li>
        }
      </ul>
      <button mat-flat-button type="button" (click)="recoveryCodes.set(null)">{{ 'I have saved them' | t }}</button>
    } @else if (status()?.enabled) {
      <p>{{ 'On. Recovery codes left: {count}' | t: { count: status()!.recoveryCodesLeft } }}</p>
      <form [formGroup]="form" (ngSubmit)="turnOff()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Current password' | t }}</mat-label>
          <input matInput type="password" formControlName="currentPassword" autocomplete="current-password" />
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Code of the app or a recovery code' | t }}</mat-label>
          <input matInput formControlName="code" autocomplete="one-time-code" />
        </mat-form-field>
        <button mat-stroked-button class="danger" type="submit" [disabled]="busy()">{{ 'Turn off' | t }}</button>
      </form>
    } @else if (setup(); as app) {
      <p>{{ 'Scan this with an authenticator app, or type the key into it. Then enter the code that it shows.' | t }}</p>
      <svg class="qr" role="img" [attr.aria-label]="'QR code' | t" [attr.viewBox]="qr().viewBox" shape-rendering="crispEdges">
        <path [attr.d]="qr().path" />
      </svg>
      <code class="key">{{ app.secret }}</code>
      <form [formGroup]="form" (ngSubmit)="turnOn()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Code of the app' | t }}</mat-label>
          <input matInput formControlName="code" inputmode="numeric" autocomplete="one-time-code" />
        </mat-form-field>
        <button mat-flat-button type="submit" [disabled]="busy()">{{ 'Turn on' | t }}</button>
      </form>
    } @else if (status()) {
      <p>{{ 'Off. With it, signing in also needs a code of an app on your phone.' | t }}</p>
      <form [formGroup]="form" (ngSubmit)="begin()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Current password' | t }}</mat-label>
          <input matInput type="password" formControlName="currentPassword" autocomplete="current-password" />
        </mat-form-field>
        <button mat-flat-button type="submit" [disabled]="busy()">{{ 'Set up' | t }}</button>
      </form>
    }
    @if (error(); as message) {
      <p class="form-error" role="alert">{{ message }}</p>
    }
  `,
  styles: `
    h3 {
      margin: 0 0 8px;
      font-size: 1rem;
    }

    form {
      display: grid;
      gap: 10px;
    }

    /* Black on white also in the dark theme, because cameras need the contrast */
    .qr {
      display: block;
      width: 200px;
      background: #fff;
      fill: #000;
    }

    .key {
      display: block;
      margin: 8px 0 16px;
      overflow-wrap: anywhere;
    }

    .codes {
      columns: 2;
      padding: 0;
      list-style: none;
    }
  `
})
export class TwoFactorSettingsComponent implements OnInit {
  private readonly i18n = inject(I18nStore);
  private readonly http = inject(HttpClient);

  readonly status = signal<TwoFactorStatus | null>(null);
  readonly setup = signal<TwoFactorSetup | null>(null);
  readonly recoveryCodes = signal<string[] | null>(null);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly form = inject(FormBuilder).nonNullable.group({
    currentPassword: ['', Validators.required],
    code: ['', Validators.required]
  });

  /** Drawn as a path, because Angular removes SVG that comes as a text. */
  readonly qr = computed(() => {
    const { data, size } = encode(this.setup()?.uri ?? '', { border: 2 });
    const path = data.flatMap((row, y) => row.map((dark, x) => (dark ? `M${x} ${y}h1v1h-1z` : ''))).join('');
    return { viewBox: `0 0 ${size} ${size}`, path };
  });

  ngOnInit(): Promise<void> {
    return this.run(() => this.loadStatus());
  }

  begin(): Promise<void> {
    return this.run(async () => {
      const { currentPassword } = this.form.getRawValue();
      const res = await firstValueFrom(this.http.post<ApiResponse<TwoFactorSetup>>(`${URL}/setup`, { currentPassword }));
      this.setup.set(res.data);
    });
  }

  turnOn(): Promise<void> {
    return this.run(async () => {
      const { code } = this.form.getRawValue();
      const res = await firstValueFrom(this.http.post<ApiResponse<{ recoveryCodes: string[] }>>(`${URL}/enable`, { code }));
      this.recoveryCodes.set(res.data?.recoveryCodes ?? null);
      this.setup.set(null);
      await this.loadStatus();
    });
  }

  turnOff(): Promise<void> {
    return this.run(async () => {
      await firstValueFrom(this.http.post(`${URL}/disable`, this.form.getRawValue()));
      await this.loadStatus();
    });
  }

  private async loadStatus(): Promise<void> {
    this.status.set((await firstValueFrom(this.http.get<ApiResponse<TwoFactorStatus>>(URL))).data);
  }

  private async run(work: () => Promise<void>): Promise<void> {
    if (this.busy()) {
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    try {
      await work();
      this.form.reset();
    } catch (error) {
      this.error.set(error instanceof HttpErrorResponse && error.error?.message
        ? this.i18n.fromApi(error.error.message)
        : this.i18n.t('Something went wrong'));
    } finally {
      this.busy.set(false);
    }
  }
}
