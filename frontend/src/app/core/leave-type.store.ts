import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { I18nStore } from './i18n.store';
import { ApiResponse, LeaveTypeRules } from './models';

const builtIn = (name: string, thaiName: string, defaultDays: number | null, countsForTeamLimit = true): LeaveTypeRules => ({
  name, thaiName, defaultDays, countsForTeamLimit, minNoticeDays: 0, attachmentThresholdDays: 0, isActive: true, builtIn: true
});

/** The types of leave and their rules. The built-in ones are there at once, and those of HR after loading. */
@Injectable({ providedIn: 'root' })
export class LeaveTypeStore {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);

  /** Also the hidden ones, because older requests have them. */
  readonly types = signal<LeaveTypeRules[]>([
    builtIn('Annual', 'ลาพักร้อน', 10),
    builtIn('Sick', 'ลาป่วย', 5, false),
    builtIn('Personal', 'ลากิจ', null),
    builtIn('Compensatory', 'ลาหยุดชดเชย', null)
  ]);
  /** What employees can ask for. */
  readonly active = computed(() => this.types().filter((type) => type.isActive));
  /** Types of HR with a balance. */
  readonly withOwnBalance = computed(() => this.types().filter((type) => !type.builtIn && type.defaultDays !== null));

  find(name: string): LeaveTypeRules | undefined {
    return this.types().find((type) => type.name === name);
  }

  async load(): Promise<void> {
    const response = await firstValueFrom(this.http.get<ApiResponse<LeaveTypeRules[]>>(`${API_BASE_URL}/api/leave-types`));
    if (response.data) {
      this.types.set(response.data);
      this.i18n.leaveTypeNames.set(Object.fromEntries(response.data.map((type) => [type.name, type.thaiName])));
    }
  }
}
