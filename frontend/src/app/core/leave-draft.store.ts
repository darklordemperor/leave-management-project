import { HttpClient } from '@angular/common/http';
import { inject, Injectable, linkedSignal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';
import { ApiResponse, LeaveDraft } from './models';

const URL = `${API_BASE_URL}/api/leave-drafts`;

/** Leave requests that are not sent yet. Only their owner sees them. */
@Injectable({ providedIn: 'root' })
export class LeaveDraftStore {
  private readonly http = inject(HttpClient);
  private readonly authStore = inject(AuthStore);

  /** Empty again after somebody else signed in. */
  readonly drafts = linkedSignal<string | undefined, LeaveDraft[]>({
    source: () => this.authStore.session()?.userId,
    computation: () => []
  });

  async load(): Promise<void> {
    this.drafts.set((await firstValueFrom(this.http.get<ApiResponse<LeaveDraft[]>>(URL))).data ?? []);
  }

  /** A new draft, or another version of the one with the id. */
  async save(id: string | null, draft: Omit<LeaveDraft, 'id' | 'updatedAt'>): Promise<void> {
    await firstValueFrom(id ? this.http.put(`${URL}/${id}`, draft) : this.http.post(URL, draft));
    await this.load();
  }

  async remove(id: string): Promise<void> {
    await firstValueFrom(this.http.delete(`${URL}/${id}`));
    this.drafts.update((drafts) => drafts.filter((draft) => draft.id !== id));
  }
}
