import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';
import { ApiResponse, NotificationItem } from './models';

@Injectable({ providedIn: 'root' })
export class NotificationStore {
  private readonly http = inject(HttpClient);
  private readonly authStore = inject(AuthStore);
  private connection: signalR.HubConnection | null = null;

  readonly notifications = signal<NotificationItem[]>([]);
  readonly unreadCount = computed(() => this.notifications().filter((notification) => !notification.isRead).length);

  async load(): Promise<void> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<NotificationItem[]>>(`${API_BASE_URL}/api/notifications`)
    );
    this.notifications.set(response.data ?? []);
  }

  async connect(): Promise<void> {
    if (this.connection || !this.authStore.accessToken()) {
      return;
    }

    this.connection = new signalR.HubConnectionBuilder()
      .withUrl(`${API_BASE_URL}/hubs/notifications`, {
        accessTokenFactory: () => this.authStore.accessToken() ?? ''
      })
      .withAutomaticReconnect()
      .build();

    this.connection.on('ReceiveNotification', (notification: NotificationItem) => {
      this.notifications.update((items) => [notification, ...items]);
    });

    await this.connection.start();
  }

  async disconnect(): Promise<void> {
    if (!this.connection) {
      return;
    }

    await this.connection.stop();
    this.connection = null;
  }

  async markRead(id: string): Promise<void> {
    await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/notifications/${id}/read`, null));
    this.notifications.update((items) => items.map((item) => item.id === id ? { ...item, isRead: true } : item));
  }

  async markAllRead(): Promise<void> {
    await firstValueFrom(this.http.patch(`${API_BASE_URL}/api/notifications/read-all`, null));
    this.notifications.update((items) => items.map((item) => ({ ...item, isRead: true })));
  }
}
