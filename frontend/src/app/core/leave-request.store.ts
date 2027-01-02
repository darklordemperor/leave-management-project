import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { I18nStore } from './i18n.store';
import { ApiResponse, ApproveResult, HalfDayPart, LeaveRequest, LeaveType, Page } from './models';

@Injectable({ providedIn: 'root' })
export class LeaveRequestStore {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private filter: Record<string, string> = {};

  readonly currentRequests = signal<LeaveRequest[]>([]);
  readonly nextCursor = signal<string | null>(null);
  readonly loading = signal(false);
  readonly loadingMore = signal(false);
  readonly loadFailed = signal(false);
  readonly submitting = signal<boolean>(false);
  readonly lastError = signal<string | null>(null);

  async load(params: Record<string, string> = {}): Promise<void> {
    this.filter = params;
    // Another page, or whoever was signed in before in this tab, may have left something here
    this.currentRequests.set([]);
    this.nextCursor.set(null);
    this.lastError.set(null);
    await this.reload();
  }

  private async reload(): Promise<void> {
    const params = this.filter;
    // Rows that are already there stay, for example after a new request
    this.loading.set(this.currentRequests().length === 0);
    this.loadFailed.set(false);
    try {
      const page = await this.fetchPage(params);
      // Meanwhile somebody may have opened a page with another list
      if (this.filter === params) {
        this.currentRequests.set(page.items);
        this.nextCursor.set(page.nextCursor);
      }
    } catch {
      this.loadFailed.set(this.filter === params);
    } finally {
      this.loading.update((loading) => loading && this.filter !== params);
    }
  }

  async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (!cursor) {
      return;
    }

    this.loadingMore.set(true);
    try {
      const page = await this.fetchPage({ ...this.filter, cursor });
      // A second click, or another list, may have been faster
      if (this.nextCursor() === cursor) {
        this.currentRequests.update((requests) => [...requests, ...page.items]);
        this.nextCursor.set(page.nextCursor);
      }
    } finally {
      this.loadingMore.set(false);
    }
  }

  async submit(request: { leaveType: LeaveType; startDate: string; endDate: string; reason: string; halfDay?: HalfDayPart; draftId?: string }): Promise<boolean> {
    if (this.submitting()) {
      return false;
    }

    this.submitting.set(true);
    this.lastError.set(null);

    try {
      await firstValueFrom(this.http.post<ApiResponse<LeaveRequest>>(`${API_BASE_URL}/api/leave-requests`, request));
      await this.reload();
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

  /** One answer for each request, or null when nothing could be sent. What was approved leaves the list. */
  async approveAll(requests: LeaveRequest[]): Promise<ApproveResult[] | null> {
    try {
      const response = await firstValueFrom(
        this.http.post<ApiResponse<ApproveResult[]>>(`${API_BASE_URL}/api/leave-requests/approve`, {
          requests: requests.map(({ id, version }) => ({ id, version }))
        })
      );
      const results = response.data ?? [];
      const approved = new Set(results.filter((result) => result.approved).map((result) => result.id));
      this.currentRequests.update((list) => list.filter((request) => !approved.has(request.id)));
      return results;
    } catch (error) {
      this.lastError.set(this.mapError(error));
      return null;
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

  /** Returns what went wrong, or null. */
  async update(
    id: string,
    request: { leaveType: LeaveType; startDate: string; endDate: string; reason: string; version: number; halfDay?: HalfDayPart }
  ): Promise<string | null> {
    try {
      await firstValueFrom(this.http.put<ApiResponse<LeaveRequest>>(`${API_BASE_URL}/api/leave-requests/${id}`, request));
      await this.reload();
      return null;
    } catch (error) {
      return this.mapError(error);
    }
  }

  /** Returns what went wrong, or null. */
  async cancel({ id }: LeaveRequest): Promise<string | null> {
    try {
      await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/leave-requests/${id}/cancel`, null));
      this.currentRequests.update((requests) =>
        requests.map((request) => request.id === id ? { ...request, status: 'Cancelled' } : request));
      return null;
    } catch (error) {
      return this.mapError(error);
    }
  }

  /** Asks the manager to cancel approved leave. Returns what went wrong, or null. */
  async requestCancellation({ id }: LeaveRequest, reason: string): Promise<string | null> {
    return this.patchAndReload(`${id}/request-cancellation`, { reason });
  }

  /** The manager agrees to cancel approved leave, or keeps it. Returns what went wrong, or null. */
  async decideCancellation({ id, version }: LeaveRequest, decision: 'approve' | 'decline'): Promise<string | null> {
    return this.patchAndReload(`${id}/cancellation/${decision}`, null, { version });
  }

  private async patchAndReload(path: string, body: object | null, params: Record<string, number> = {}): Promise<string | null> {
    try {
      await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/leave-requests/${path}`, body, { params }));
      await this.reload();
      return null;
    } catch (error) {
      return this.mapError(error);
    }
  }

  /** After files were added or deleted. */
  setAttachmentCount(id: string, attachmentCount: number): void {
    this.currentRequests.update((requests) =>
      requests.map((request) => request.id === id ? { ...request, attachmentCount } : request));
  }

  addComment(id: string): void {
    this.currentRequests.update((requests) =>
      requests.map((request) => request.id === id ? { ...request, commentCount: (request.commentCount ?? 0) + 1 } : request));
  }

  private mapError(error: unknown): string {
    if (!(error instanceof HttpErrorResponse)) {
      return this.i18n.t('Something went wrong');
    }

    const body = typeof error.error === 'object' && error.error !== null
      ? error.error as Partial<ApiResponse<unknown>>
      : null;
    const code = body?.code ?? '';
    const message = body?.message ?? (typeof error.error === 'string' ? error.error : '');

    if (error.status === 409 && code === 'DUPLICATE_REQUEST') {
      return this.i18n.t('Duplicate request detected');
    }

    if (error.status === 409 && code === 'OVERLAPPING_REQUEST') {
      return this.i18n.t('You have an overlapping request');
    }

    if (error.status === 409 && code === 'CONCURRENT_MODIFICATION') {
      return this.i18n.t('Please refresh and retry');
    }

    if (error.status === 422 && code === 'INSUFFICIENT_BALANCE') {
      return this.i18n.t('Insufficient leave balance');
    }

    return message ? this.i18n.fromApi(message) : this.i18n.t('Request failed');
  }
}
