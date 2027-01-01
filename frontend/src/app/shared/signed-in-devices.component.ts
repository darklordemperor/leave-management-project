import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatSnackBar } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ApiResponse, SignedInDevice } from '../core/models';
import { LOCALES } from './date-only';
import { TranslatePipe } from './translate.pipe';

// The order matters: Edge and Opera also say that they are Chrome, and Chrome that it is Safari
const BROWSERS: [RegExp, string][] = [
  [/Edg\w*\//, 'Edge'], [/OPR\//, 'Opera'], [/Firefox\/|FxiOS\//, 'Firefox'], [/Chrome\/|CriOS\//, 'Chrome'], [/Safari\//, 'Safari']
];
const SYSTEMS: [RegExp, string][] = [
  [/iPhone|iPad/, 'iOS'], [/Android/, 'Android'], [/Windows/, 'Windows'], [/Mac OS X/, 'macOS'], [/Linux/, 'Linux']
];

/** Where the user is signed in, and ends one of these sessions. */
@Component({
  selector: 'app-signed-in-devices',
  imports: [MatButtonModule, TranslatePipe],
  template: `
    @if (failed()) {
      <p class="form-error" role="alert">{{ 'This could not be loaded.' | t }}</p>
    }
    <ul>
      @for (device of devices(); track device.id) {
        <li>
          <span>
            <strong>{{ nameOf(device) }}</strong>
            @if (device.isCurrent) {
              ({{ 'this device' | t }})
            }
            <br />
            <span class="muted">{{ 'Last used {time}' | t: { time: formatDate(device.lastUsedAt) } }}{{ device.ipAddress ? ' · ' + device.ipAddress : '' }}</span>
          </span>
          @if (!device.isCurrent) {
            <button
              mat-button
              class="danger"
              [attr.aria-label]="'Sign out {name}' | t: { name: nameOf(device) }"
              (click)="end(device)">{{ 'Sign out' | t }}</button>
          }
        </li>
      }
    </ul>
  `,
  styles: `
    ul {
      display: grid;
      gap: 8px;
      margin: 0 0 12px;
      padding: 0;
      list-style: none;
    }

    li {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 12px;
    }
  `
})
export class SignedInDevicesComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);

  readonly devices = signal<SignedInDevice[]>([]);
  readonly failed = signal(false);

  async ngOnInit(): Promise<void> {
    try {
      const response = await firstValueFrom(this.http.get<ApiResponse<SignedInDevice[]>>(`${API_BASE_URL}/api/auth/sessions`));
      this.devices.set(response.data ?? []);
    } catch {
      this.failed.set(true);
    }
  }

  async end({ id }: SignedInDevice): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/auth/sessions/${id}`));
    } catch (error) {
      // 404: it has ended already
      if (!(error instanceof HttpErrorResponse && error.status === 404)) {
        this.snackBar.open(this.i18n.t('Something went wrong'), this.i18n.t('Close'), { duration: 3000 });
        return;
      }
    }

    this.devices.update((devices) => devices.filter((device) => device.id !== id));
    this.snackBar.open(this.i18n.t('Device signed out'), this.i18n.t('Close'), { duration: 2500 });
  }

  /** For example "Chrome, Windows". */
  nameOf({ userAgent }: SignedInDevice): string {
    const find = (names: [RegExp, string][]) => names.find(([pattern]) => pattern.test(userAgent ?? ''))?.[1];
    return [find(BROWSERS), find(SYSTEMS)].filter(Boolean).join(', ') || this.i18n.t('Unknown device');
  }

  formatDate(value: string): string {
    return new Intl.DateTimeFormat(LOCALES[this.i18n.lang()], { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));
  }
}
