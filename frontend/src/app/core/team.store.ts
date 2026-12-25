import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toDateOnly } from '../shared/date-only';
import { API_BASE_URL } from './api';
import { ApiResponse, LeaveAvailability, TeamLeaveLimit } from './models';

/** How many people of a team may be away, and what that leaves for an employee. */
@Injectable({ providedIn: 'root' })
export class TeamStore {
  private readonly http = inject(HttpClient);

  readonly availability = signal<LeaveAvailability | null>(null);
  readonly fullDays = computed(() => new Set(this.availability()?.fullDays ?? []));
  readonly limit = signal<number | null>(null);

  /** For the next year. Later days are only checked when the request is sent. */
  async loadAvailability(): Promise<void> {
    const from = new Date();
    const to = new Date(from);
    to.setDate(to.getDate() + 365);
    const response = await firstValueFrom(
      this.http.get<ApiResponse<LeaveAvailability>>(`${API_BASE_URL}/api/leave-availability`, {
        params: { from: toDateOnly(from), to: toDateOnly(to) }
      })
    );
    this.availability.set(response.data);
  }

  async loadLimit(): Promise<void> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<TeamLeaveLimit>>(`${API_BASE_URL}/api/team/leave-limit`)
    );
    this.limit.set(response.data?.maxAwayPerDay ?? null);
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
      return (error instanceof HttpErrorResponse && error.error?.message) || 'The limit could not be saved';
    }
  }
}
