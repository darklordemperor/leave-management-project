import { Location } from '@angular/common';
import { Component, computed, effect, inject, untracked } from '@angular/core';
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
import { I18nStore, Text } from './core/i18n.store';
import { LeaveTypeStore } from './core/leave-type.store';
import { NotificationStore } from './core/notification.store';
import { PushStore } from './core/push.store';
import { ThemeStore } from './core/theme.store';
import { UserRole } from './core/models';
import { PageSkeletonComponent } from './shared/page-skeleton.component';
import { ReadableDatesPipe } from './shared/readable-dates.pipe';
import { SkeletonComponent } from './shared/skeleton.component';
import { TranslatePipe } from './shared/translate.pipe';

const PAGES: { path: string; label: Text; icon: string; roles?: UserRole[] }[] = [
  { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
  { path: '/team/calendar', label: 'Calendar', icon: 'calendar_month' },
  { path: '/employee/leave', label: 'My leave', icon: 'event', roles: ['Employee', 'Manager'] },
  { path: '/manager/requests', label: 'Team requests', icon: 'groups', roles: ['Manager'] },
  { path: '/admin/users', label: 'Administration', icon: 'manage_accounts', roles: ['HRAdmin'] },
  { path: '/admin/leave', label: 'Leave requests', icon: 'event', roles: ['HRAdmin'] }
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
    SkeletonComponent,
    TranslatePipe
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
  private readonly push = inject(PushStore);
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
    return role ? PAGES.filter((page) => !page.roles || page.roles.includes(role)) : [];
  });

  constructor() {
    const leaveTypes = inject(LeaveTypeStore);
    effect(() => {
      if (this.authStore.session()?.userId) {
        // Without them only the built-in types can be chosen
        leaveTypes.load().catch(() => undefined);
      }
    });

    const userId = computed(() => this.authStore.session()?.userId);
    effect(() => {
      if (userId()) {
        untracked(() => this.push.start()).catch(() => undefined);
      }
    });
  }

  async markRead(id: string): Promise<void> {
    await this.notificationStore.markRead(id);
  }

  async markAllRead(): Promise<void> {
    await this.notificationStore.markAllRead();
  }

  async openSettings(): Promise<void> {
    // Few people need it, so it is not part of the first download
    const { AccountSettingsDialogComponent } = await import('./shared/account-settings-dialog.component');
    this.dialog.open(AccountSettingsDialogComponent, { width: '440px' });
  }

  async logout(): Promise<void> {
    await this.notificationStore.disconnect();
    // Whoever uses this device next gets nothing. After an expired session it stays on for the same user
    await this.push.turnOff().catch(() => undefined);
    await this.authStore.logout();
  }
}
