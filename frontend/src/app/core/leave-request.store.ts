import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { ApiResponse, LeaveRequest, LeaveType, Page } from './models';

@Injectable({ providedIn: 'root' })
export class LeaveRequestStore {
  private readonly http = inject(HttpClient);
  private filter: Record<string, string> = {};

  readonly currentRequests = signal<LeaveRequest[]>([]);
  readonly nextCursor = signal<string | null>(null);
  readonly submitting = signal<boolean>(false);
  readonly lastError = signal<string | null>(null);

  async load(params: Record<string, string> = {}): Promise<void> {
    this.filter = params;
    const page = await this.fetchPage(params);
    this.currentRequests.set(page.items);
    this.nextCursor.set(page.nextCursor);
  }

  async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor) {
      return;
    }

    const page = await this.fetchPage({ ...this.filter, cursor });
    // A second click, or another list, may have been faster
    if (this.nextCursor() === cursor) {
      this.currentRequests.update((requests) => [...requests, ...page.items]);
      this.nextCursor.set(page.nextCursor);
    }
  }

  async submit(request: { leaveType: LeaveType; startDate: string; endDate: string; reason: string }): Promise<boolean> {
    if (this.submitting()) {
      return false;
    }

    this.submitting.set(true);
    this.lastError.set(null);

    try {
      await firstValueFrom(this.http.post<ApiResponse<LeaveRequest>>(`${API_BASE_URL}/api/leave-requests`, request));
      await this.load(this.filter);
      return true;
    } catch (error) {
      this.lastError.set(this.mapError(error));
      return false;
    } finally {
      this.submitting.set(false);
    }
  }

  /** The version makes the API refuse the decision when the employee changed the request meanwhile. */
  async approveOptimistic({ id, version }: LeaveRequest): Promise<boolean> {
    const previous = this.currentRequests();
    this.currentRequests.update((requests) => requests.filter((request) => request.id !== id));

    try {
      await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/leave-requests/${id}/approve`, null, { params: { version } }));
      return true;
    } catch (error) {
      this.currentRequests.set(previous);
      this.lastError.set(this.mapError(error));
      return false;
    }
  }

  async reject({ id, version }: LeaveRequest, rejectionReason: string): Promise<boolean> {
    try {
      await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/leave-requests/${id}/reject`, { rejectionReason, version }));
      this.currentRequests.update((requests) => requests.filter((request) => request.id !== id));
      return true;
    } catch (error) {
      this.lastError.set(this.mapError(error));
      return false;
    }
  }

  /** One page that is not kept here. */
  async fetchPage(params: Record<string, string>): Promise<Page<LeaveRequest>> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<Page<LeaveRequest>>>(`${API_BASE_URL}/api/leave-requests`, { params })
    );
    return response.data ?? { items: [], nextCursor: null };
  }

  private mapError(error: unknown): string {
    if (!(error instanceof HttpErrorResponse)) {
      return 'Something went wrong';
    }

    const body = typeof error.error === 'object' && error.error !== null
      ? error.error as Partial<ApiResponse<unknown>>
      : null;
    const code = body?.code ?? '';
    const message = body?.message ?? (typeof error.error === 'string' ? error.error : '');

    if (error.status === 409 && code === 'DUPLICATE_REQUEST') {
      return 'Duplicate request detected';
    }

    if (error.status === 409 && code === 'OVERLAPPING_REQUEST') {
      return 'You have an overlapping request';
    }

    if (error.status === 409 && code === 'CONCURRENT_MODIFICATION') {
      return 'Please refresh and retry';
    }

    if (error.status === 422 && code === 'INSUFFICIENT_BALANCE') {
      return 'Insufficient leave balance';
    }

    return message || 'Request failed';
  }
}
