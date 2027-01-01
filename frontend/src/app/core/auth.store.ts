import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { ApiResponse, AuthResponse, AuthSession, UserRole } from './models';

@Injectable({ providedIn: 'root' })
export class AuthStore {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private refreshing: Promise<string | null> | null = null;

  readonly session = signal<AuthSession | null>(null);
  readonly isAuthenticated = computed(() => this.session() !== null);
  readonly role = computed(() => this.session()?.role ?? null);
  readonly accessToken = computed(() => this.session()?.accessToken ?? null);

  async login(username: string, password: string, more: { newPassword?: string; code?: string } = {}): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<ApiResponse<AuthResponse>>(`${API_BASE_URL}/api/auth/login`, { username, password, ...more }, { withCredentials: true })
    );
    this.setSession(this.requireData(response), username);
  }

  async register(payload: {
    username: string;
    password: string;
    registerKey: string;
    role: 'Manager' | 'Employee';
    firstName: string;
    lastName: string;
    department: string;
    managerUsername?: string | null;
  }): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<ApiResponse<AuthResponse>>(`${API_BASE_URL}/api/auth/register`, payload, { withCredentials: true })
    );
    this.setSession(this.requireData(response), payload.username);
  }

  /** Requests that fail at the same time share one refresh, because a refresh token works only once. */
  refresh(): Promise<string | null> {
    this.refreshing ??= this.requestNewTokens().finally(() => (this.refreshing = null));
    return this.refreshing;
  }

  private async requestNewTokens(): Promise<string | null> {
    try {
      const response = await firstValueFrom(
        this.http.post<ApiResponse<AuthResponse>>(`${API_BASE_URL}/api/auth/refresh`, {}, { withCredentials: true })
      );
      const auth = this.requireData(response);
      this.setSession(auth, this.session()?.username ?? this.readTokenClaim(auth.accessToken, 'username'));
      return auth.accessToken;
    } catch {
      this.clear();
      await this.router.navigateByUrl('/auth/login');
      return null;
    }
  }

  async logout(): Promise<void> {
    const refreshToken = this.session()?.refreshToken;
    try {
      await firstValueFrom(
        this.http.post(`${API_BASE_URL}/api/auth/logout`, { refreshToken }, { withCredentials: true })
      );
    } finally {
      this.clear();
      await this.router.navigateByUrl('/auth/login');
    }
  }

  clear(): void {
    this.session.set(null);
  }

  private setSession(response: AuthResponse, fallbackUsername: string): void {
    const role = this.readTokenClaim(response.accessToken, 'role') as UserRole;
    const username = this.readTokenClaim(response.accessToken, 'username') || fallbackUsername;
    const userId = this.readTokenClaim(response.accessToken, 'sub');
    this.session.set({
      accessToken: response.accessToken,
      refreshToken: response.refreshToken,
      username,
      role,
      userId
    });
  }

  private requireData(response: ApiResponse<AuthResponse>): AuthResponse {
    if (!response.success || !response.data) {
      throw new Error(response.message ?? 'Authentication failed');
    }

    return response.data;
  }

  private readTokenClaim(token: string, claim: string): string {
    const [, payload] = token.split('.');
    if (!payload) {
      return '';
    }

    const json = JSON.parse(atob(payload.replace(/-/g, '+').replace(/_/g, '/')));
    return json[claim] ?? '';
  }
}
