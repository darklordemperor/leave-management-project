import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, linkedSignal, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MONDAY_TO_FRIDAY, toDateOnly, Weekday, WEEKDAYS } from '../shared/date-only';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';
import { I18nStore } from './i18n.store';
import { ApiResponse, BlockedPeriod, LeaveAvailability, TeamLeaveLimit } from './models';

/** How many people of a team may be away, and what that leaves for an employee. */
@Injectable({ providedIn: 'root' })
export class TeamStore {
  private readonly http = inject(HttpClient);
  private readonly authStore = inject(AuthStore);
  private readonly i18n = inject(I18nStore);

  /** Null as long as it is not known, also after somebody else signed in. */
  readonly availability = linkedSignal<string | undefined, LeaveAvailability | null>({
    source: () => this.authStore.session()?.userId,
    computation: () => null
  });
  /** Only without a value to show: a refresh leaves the old one on the screen. */
  readonly availabilityLoading = signal(false);
  readonly fullDays = computed(() => new Set(this.availability()?.fullDays ?? []));
  /** Days on which HR allows no planned leave. */
  readonly blockedPeriods = linkedSignal<string | undefined, BlockedPeriod[]>({
    source: () => this.authStore.session()?.userId,
    computation: () => []
  });
  readonly holidays = computed(() => new Set(this.availability()?.holidays ?? []));
  /** As numbers of Date.getDay(). */
  readonly workingDays = computed(() => {
    const names = this.availability()?.workingDays;
    return names ? new Set(names.map((name) => WEEKDAYS.indexOf(name as Weekday))) : MONDAY_TO_FRIDAY;
  });
  /** Null means no limit, undefined that it is not known. */
  readonly limit = linkedSignal<string | undefined, number | null | undefined>({
    source: () => this.authStore.session()?.userId,
    computation: () => undefined
  });
  readonly limitLoading = signal(false);

  /** For the next year. Later days are only checked when the request is sent. */
  async loadAvailability(): Promise<void> {
    const from = new Date();
    const to = new Date(from);
    to.setDate(to.getDate() + 365);
    this.availabilityLoading.set(this.availability() === null);
    try {
      const response = await firstValueFrom(
        this.http.get<ApiResponse<LeaveAvailability>>(`${API_BASE_URL}/api/leave-availability`, {
          params: { from: toDateOnly(from), to: toDateOnly(to) }
        })
      );
      this.availability.set(response.data);
    } finally {
      this.availabilityLoading.set(false);
    }
  }

  async loadBlockedPeriods(): Promise<void> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<BlockedPeriod[]>>(`${API_BASE_URL}/api/blocked-periods`)
    );
    const today = toDateOnly(new Date());
    this.blockedPeriods.set((response.data ?? []).filter((period) => period.endDate >= today));
  }

  async loadLimit(): Promise<void> {
    this.limitLoading.set(this.limit() === undefined);
    try {
      const response = await firstValueFrom(
        this.http.get<ApiResponse<TeamLeaveLimit>>(`${API_BASE_URL}/api/team/leave-limit`)
      );
      this.limit.set(response.data?.maxAwayPerDay ?? null);
    } finally {
      this.limitLoading.set(false);
    }
  }

  /** Returns what went wrong, or null. */
  async saveLimit(maxAwayPerDay: number | null): Promise<string | null> {
    try {
      await firstValueFrom(
        this.http.put<ApiResponse<TeamLeaveLimit>>(`${API_BASE_URL}/api/team/leave-limit`, { maxAwayPerDay })
      );
      this.limit.set(maxAwayPerDay);
      return null;
    } catch (error) {
      return error instanceof HttpErrorResponse && error.error?.message
        ? this.i18n.fromApi(error.error.message)
        : this.i18n.t('The limit could not be saved');
    }
  }
}
