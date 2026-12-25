import { HttpClient } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';
import { ApiResponse, NotificationItem, NotificationPage } from './models';

/** Waits a little longer each time, but never gives up: another backend takes over, or the same one comes back. */
const RETRY_DELAYS = [0, 1_000, 3_000, 10_000];
const retryDelay = (retries: number) => RETRY_DELAYS[retries] ?? 30_000;

@Injectable({ providedIn: 'root' })
export class NotificationStore {
  private readonly http = inject(HttpClient);
  private readonly authStore = inject(AuthStore);
  private connection: signalR.HubConnection | null = null;

  readonly notifications = signal<NotificationItem[]>([]);
  /** Counted by the API, because older unread notifications can be on pages that are not loaded. */
  readonly unreadCount = signal(0);
  readonly loading = signal(false);

  /** After signing in. The app also works without notifications, so problems here are not shown. */
  async start(): Promise<void> {
    // Whoever was signed in before in this tab
    await this.disconnect();
    this.notifications.set([]);
    this.unreadCount.set(0);
    await Promise.allSettled([this.load(), this.connect()]);
  }

  async load(): Promise<void> {
    this.loading.set(this.notifications().length === 0);
    try {
      const response = await firstValueFrom(
        this.http.get<ApiResponse<NotificationPage>>(`${API_BASE_URL}/api/notifications`)
      );
      this.notifications.set(response.data?.items ?? []);
      this.unreadCount.set(response.data?.unreadCount ?? 0);
    } finally {
      this.loading.set(false);
    }
  }

  async connect(): Promise<void> {
    if (this.connection || !this.authStore.accessToken()) {
      return;
    }

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(`${API_BASE_URL}/hubs/notifications`, {
        accessTokenFactory: () => this.authStore.accessToken() ?? '',
        // One request instead of several that would all have to reach the same backend
        transport: signalR.HttpTransportType.WebSockets,
        skipNegotiation: true
      })
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: ({ previousRetryCount }) => retryDelay(previousRetryCount) })
      .build();
    this.connection = connection;

    connection.on('ReceiveNotification', (notification: NotificationItem) => {
      this.notifications.update((items) => [notification, ...items]);
      this.unreadCount.update((count) => count + 1);
    });

    // What arrived while the connection was away
    connection.onreconnected(() => void this.load().catch(() => undefined));

    await this.open(connection, 0);
  }

  /** `withAutomaticReconnect` only helps after the first connection. */
  private async open(connection: signalR.HubConnection, retries: number): Promise<void> {
    try {
      await connection.start();
      if (retries > 0) {
        await this.load();
      }
    } catch {
      setTimeout(() => {
        if (this.connection === connection && connection.state === signalR.HubConnectionState.Disconnected) {
          void this.open(connection, retries + 1);
        }
      }, retryDelay(retries + 1));
    }
  }

  async disconnect(): Promise<void> {
    if (!this.connection) {
      return;
    }

    const connection = this.connection;
    this.connection = null;
    await connection.stop();
  }

  async markRead(id: string): Promise<void> {
    await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/notifications/${id}/read`, null));
    if (this.notifications().some((item) => item.id === id && !item.isRead)) {
      this.unreadCount.update((count) => Math.max(0, count - 1));
    }
    this.notifications.update((items) => items.map((item) => item.id === id ? { ...item, isRead: true } : item));
  }

  async markAllRead(): Promise<void> {
    await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/notifications/read-all`, null));
    this.notifications.update((items) => items.map((item) => ({ ...item, isRead: true })));
    this.unreadCount.set(0);
  }
}
