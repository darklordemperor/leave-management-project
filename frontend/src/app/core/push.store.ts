import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';
import { I18nStore } from './i18n.store';
import { ApiResponse } from './models';

const URL = `${API_BASE_URL}/api/notifications/push`;
/** Who turned it on in this browser. Others who sign in here must not get their messages, nor send theirs here. */
const OWNER_KEY = 'leave_push_owner';

/** Notifications of the device itself, which also arrive while the app is closed. */
@Injectable({ providedIn: 'root' })
export class PushStore {
  private readonly http = inject(HttpClient);
  private readonly authStore = inject(AuthStore);
  private readonly i18n = inject(I18nStore);

  /** An iPhone only has it after the app was added to the home screen. */
  readonly supported = 'serviceWorker' in navigator && 'PushManager' in globalThis && 'Notification' in globalThis;
  private readonly publicKey = signal<string | null>(null);
  /** Whether the server can send messages at all. */
  readonly available = computed(() => this.publicKey() !== null);
  readonly enabled = signal(false);

  async load(): Promise<void> {
    const { data } = await firstValueFrom(this.http.get<ApiResponse<{ publicKey: string | null }>>(URL));
    this.publicKey.set(data?.publicKey ?? null);
    this.enabled.set(this.isOwner() && !!(await this.subscription()));
  }

  /** Only after a click, because the browser asks the user. False when the user says no. */
  async turnOn(): Promise<boolean> {
    if ((await Notification.requestPermission()) !== 'granted') {
      return false;
    }

    const registration = await navigator.serviceWorker.getRegistration();
    if (!registration) {
      throw new Error('There is no service worker');
    }

    // One with another key of the server would be in the way
    await (await registration.pushManager.getSubscription())?.unsubscribe();
    const subscription = await registration.pushManager.subscribe({
      userVisibleOnly: true,
      applicationServerKey: this.publicKey()!
    });
    await this.send(subscription);
    this.writeOwner(this.authStore.session()?.userId ?? null);
    this.enabled.set(true);
    return true;
  }

  async turnOff(): Promise<void> {
    const subscription = await this.subscription();
    this.enabled.set(false);
    if (!subscription) {
      return;
    }

    if (this.isOwner()) {
      await firstValueFrom(this.http.post(`${URL}/unsubscribe`, { endpoint: subscription.endpoint })).catch(() => undefined);
    }
    // Also enough alone: the push service then refuses the messages, and the server forgets the browser
    this.writeOwner(null);
    await subscription.unsubscribe();
  }

  /** After signing in: tells the server again, because browsers change their address, or ends what somebody else turned on. */
  async start(): Promise<void> {
    const subscription = await this.subscription();
    if (!subscription) {
      return;
    }

    if (this.isOwner()) {
      await this.send(subscription);
    } else {
      await this.turnOff();
    }
  }

  private async send(subscription: PushSubscription): Promise<void> {
    const { endpoint, keys } = subscription.toJSON();
    await firstValueFrom(this.http.post(`${URL}/subscribe`, {
      endpoint, p256dh: keys?.['p256dh'], auth: keys?.['auth'], language: this.i18n.lang()
    }));
  }

  private async subscription(): Promise<PushSubscription | null> {
    return this.supported
      ? (await (await navigator.serviceWorker.getRegistration())?.pushManager.getSubscription()) ?? null
      : null;
  }

  private isOwner(): boolean {
    const userId = this.authStore.session()?.userId;
    return !!userId && localStorage.getItem(OWNER_KEY) === userId;
  }

  private writeOwner(userId: string | null): void {
    if (userId) {
      localStorage.setItem(OWNER_KEY, userId);
    } else {
      localStorage.removeItem(OWNER_KEY);
    }
  }
}
