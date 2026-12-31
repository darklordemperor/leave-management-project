import { Location } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatBadgeModule } from '@angular/material/badge';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatToolbarModule } from '@angular/material/toolbar';
import { NavigationEnd, NavigationError, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthStore } from './core/auth.store';
import { I18nStore } from './core/i18n.store';
import { NotificationStore } from './core/notification.store';
import { ThemeStore } from './core/theme.store';
import { UserRole } from './core/models';
import { AccountSettingsDialogComponent } from './shared/account-settings-dialog.component';
import { PageSkeletonComponent } from './shared/page-skeleton.component';
import { ReadableDatesPipe } from './shared/readable-dates.pipe';
import { SkeletonComponent } from './shared/skeleton.component';

const PAGES: { path: string; key: string; icon: string; role?: UserRole }[] = [
  { path: '/dashboard', key: 'dashboard', icon: 'dashboard' },
  { path: '/team/calendar', key: 'calendar', icon: 'calendar_month' },
  { path: '/employee/leave', key: 'myLeave', icon: 'event', role: 'Employee' },
  { path: '/manager/requests', key: 'teamRequests', icon: 'groups', role: 'Manager' },
  { path: '/admin/users', key: 'users', icon: 'manage_accounts', role: 'HRAdmin' }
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
  readonly i18n = inject(I18nStore);
  readonly theme = inject(ThemeStore);
  private readonly dialog = inject(MatDialog);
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
    const dict = this.i18n.dict();
    return role
      ? PAGES.filter((page) => !page.role || page.role === role).map((page) => ({ ...page, label: dict[page.key] ?? page.key }))
      : [];
  });

  async markRead(id: string): Promise<void> {
    await this.notificationStore.markRead(id);
  }

  async markAllRead(): Promise<void> {
    await this.notificationStore.markAllRead();
  }

  openSettings(): void {
    this.dialog.open(AccountSettingsDialogComponent, { width: '440px' });
  }

  async logout(): Promise<void> {
    await this.notificationStore.disconnect();
    await this.authStore.logout();
  }
}
