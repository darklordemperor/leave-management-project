import { Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatBadgeModule } from '@angular/material/badge';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatMenuModule } from '@angular/material/menu';
import { MatToolbarModule } from '@angular/material/toolbar';
import { RouterLink, RouterOutlet } from '@angular/router';
import { AuthStore } from './core/auth.store';
import { NotificationStore } from './core/notification.store';
import { RoleVisibleDirective } from './shared/role-visible.directive';

@Component({
  selector: 'app-root',
  imports: [
    RouterLink,
    RouterOutlet,
    MatButtonModule,
    MatBadgeModule,
    MatIconModule,
    MatListModule,
    MatMenuModule,
    RoleVisibleDirective,
    MatToolbarModule
  ],
  templateUrl: './app.html',
  styleUrl: './app.scss'
})
export class App {
  readonly authStore = inject(AuthStore);
  readonly notificationStore = inject(NotificationStore);

  async markRead(id: string): Promise<void> {
    await this.notificationStore.markRead(id);
  }

  async markAllRead(): Promise<void> {
    await this.notificationStore.markAllRead();
  }

  async logout(): Promise<void> {
    await this.notificationStore.disconnect();
    await this.authStore.logout();
  }
}
