import { computed, Injectable, signal } from '@angular/core';

export type AppLanguage = 'en' | 'th';

const STORAGE_KEY = 'leave_lang';

const TRANSLATIONS: Record<AppLanguage, Record<string, string>> = {
  en: {
    brand: 'Leave Management',
    dashboard: 'Dashboard',
    calendar: 'Calendar',
    myLeave: 'My leave',
    teamRequests: 'Team requests',
    users: 'Users',
    signIn: 'Sign in',
    logOut: 'Log out',
    settings: 'Account settings',
    notifications: 'Notifications',
    noNotifications: 'No notifications yet.',
    markAllRead: 'Mark all as read'
  },
  th: {
    brand: 'ระบบจัดการวันลา',
    dashboard: 'แดชบอร์ด',
    calendar: 'ปฏิทินทีม',
    myLeave: 'การลาของฉัน',
    teamRequests: 'คำขอของทีม',
    users: 'จัดการผู้ใช้',
    signIn: 'เข้าสู่ระบบ',
    logOut: 'ออกจากระบบ',
    settings: 'ตั้งค่าบัญชี',
    notifications: 'การแจ้งเตือน',
    noNotifications: 'ยังไม่มีการแจ้งเตือน',
    markAllRead: 'อ่านทั้งหมดแล้ว'
  }
};

@Injectable({ providedIn: 'root' })
export class I18nStore {
  readonly lang = signal<AppLanguage>(this.readInitial());
  readonly dict = computed(() => TRANSLATIONS[this.lang()]);

  t(key: string): string {
    return this.dict()[key] ?? key;
  }

  toggle(): void {
    const next: AppLanguage = this.lang() === 'en' ? 'th' : 'en';
    this.lang.set(next);
    try {
      globalThis.localStorage?.setItem(STORAGE_KEY, next);
    } catch {
      // Ignore storage errors in restricted contexts
    }
  }

  private readInitial(): AppLanguage {
    try {
      return globalThis.localStorage?.getItem(STORAGE_KEY) === 'th' ? 'th' : 'en';
    } catch {
      return 'en';
    }
  }
}
