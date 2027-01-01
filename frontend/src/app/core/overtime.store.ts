import { HttpClient } from '@angular/common/http';
import { inject, Injectable, linkedSignal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';
import { ApiResponse, CompensatoryBalance, OvertimeRequest, Page } from './models';

const URL = `${API_BASE_URL}/api/overtime-requests`;

/** Time off for overtime. */
@Injectable({ providedIn: 'root' })
export class OvertimeStore {
  private readonly http = inject(HttpClient);
  private readonly authStore = inject(AuthStore);

  /** Null as long as it is not known, also after somebody else signed in. */
  readonly balance = linkedSignal<string | undefined, CompensatoryBalance | null>({
    source: () => this.authStore.session()?.userId,
    computation: () => null
  });

  async loadBalance(): Promise<void> {
    this.balance.set((await firstValueFrom(this.http.get<ApiResponse<CompensatoryBalance>>(`${URL}/balance`))).data);
  }

  /** The own requests, or those that the user has to decide. */
  async fetchPage(toDecide: boolean, cursor: string | null): Promise<Page<OvertimeRequest>> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<Page<OvertimeRequest>>>(URL, { params: { ...(toDecide && { toDecide }), ...(cursor && { cursor }) } })
    );
    return response.data ?? { items: [], nextCursor: null };
  }

  async ask(request: Pick<OvertimeRequest, 'workedOn' | 'days' | 'reason'>): Promise<void> {
    await firstValueFrom(this.http.post(URL, request));
  }

  async cancel(id: string): Promise<void> {
    await firstValueFrom(this.http.patch(`${URL}/${id}/cancel`, null));
  }

  async approve(id: string): Promise<void> {
    await firstValueFrom(this.http.patch(`${URL}/${id}/approve`, null));
  }

  async reject(id: string, rejectionReason: string): Promise<void> {
    await firstValueFrom(this.http.patch(`${URL}/${id}/reject`, { rejectionReason }));
  }
}
