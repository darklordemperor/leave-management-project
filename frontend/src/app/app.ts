import { Location } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatBadgeModule } from '@angular/material/badge';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatToolbarModule } from '@angular/material/toolbar';
import { NavigationEnd, NavigationError, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthStore } from './core/auth.store';
import { NotificationStore } from './core/notification.store';
import { UserRole } from './core/models';
import { PageSkeletonComponent } from './shared/page-skeleton.component';
import { ReadableDatesPipe } from './shared/readable-dates.pipe';
import { SkeletonComponent } from './shared/skeleton.component';

const PAGES: { path: string; label: string; icon: string; role?: UserRole }[] = [
  { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
  { path: '/employee/leave', label: 'My leave', icon: 'event', role: 'Employee' },
  { path: '/manager/requests', label: 'Team requests', icon: 'groups', role: 'Manager' },
  { path: '/admin/users', label: 'Users', icon: 'manage_accounts', role: 'HRAdmin' }
];

@Component({
  selector: 'app-root',
  imports: [
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    MatButtonModule,
    MatBadgeModule,
    MatIconModule,
    MatMenuModule,
    MatToolbarModule,
    PageSkeletonComponent,
    ReadableDatesPipe,
    SkeletonComponent
  ],
  templateUrl: './app.html',
  styleUrl: './app.scss'
})
export class App {
  readonly authStore = inject(AuthStore);
  readonly notificationStore = inject(NotificationStore);
  private readonly firstPath = inject(Location).path().split(/[?#]/)[0];
  private readonly opened = toSignal(
    inject(Router).events.pipe(
      filter((event) => event instanceof NavigationEnd || event instanceof NavigationError),
      map(() => true)
    ),
    { initialValue: false }
  );
  /** The page that the guard still checks after a reload. The pages for signing in open at once. */
  readonly opening = computed(() => this.opened() || this.firstPath.startsWith('/auth/') ? null : this.firstPath || '/');
  /** The pages of the own role. Nothing when nobody is signed in. */
  readonly links = computed(() => {
    const role = this.authStore.role();
    return role ? PAGES.filter((page) => !page.role || page.role === role) : [];
  });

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
