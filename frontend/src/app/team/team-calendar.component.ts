import { HttpClient } from '@angular/common/http';
import { Component, computed, HostListener, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ApiResponse, CalendarFeedToken, PublicHoliday, TeamCalendarEntry, TeamCalendarResponse } from '../core/models';
import { LOCALES, toDateOnly } from '../shared/date-only';
import { ListStateComponent } from '../shared/list-state.component';
import { ReadableDatesPipe } from '../shared/readable-dates.pipe';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

interface CalendarCell {
  date: string;
  day: number;
  inMonth: boolean;
  isWeekend: boolean;
  holiday?: PublicHoliday;
  entries: TeamCalendarEntry[];
}

@Component({
  selector: 'app-team-calendar',
  imports: [MatButtonModule, MatCardModule, MatIconModule, MatSnackBarModule, ListStateComponent, ReadableDatesPipe, LeaveTypeNamePipe, TranslatePipe],
  template: `
    <section class="content-layout single">
      <div class="header-row">
        <h1 class="page-title">{{ 'Team calendar' | t }}</h1>
        <div class="month-nav">
          <button mat-stroked-button (click)="copyIcalLink()">{{ 'Subscribe (.ics)' | t }}</button>
          <button mat-icon-button [attr.aria-label]="'Previous month' | t" (click)="shiftMonth(-1)"><mat-icon>chevron_left</mat-icon></button>
          <strong aria-live="polite">{{ monthLabel() }}</strong>
          <button mat-icon-button [attr.aria-label]="'Next month' | t" (click)="shiftMonth(1)"><mat-icon>chevron_right</mat-icon></button>
        </div>
      </div>

      <mat-card>
        <mat-card-content>
          <app-list-state [loading]="loading()" [failed]="failed()" (retry)="load()" />
          @if (!loading() && !failed()) {
            <div class="weekdays">
              @for (name of weekdays; track name) {
                <span>{{ name | t }}</span>
              }
            </div>
            <div class="calendar-grid">
              @for (cell of cells(); track cell.date) {
                <div class="cell" tabindex="0" [attr.aria-label]="cell.date | readableDates" [class.out]="!cell.inMonth" [class.weekend]="cell.isWeekend">
                  <div class="day-number">{{ cell.day }}</div>
                  @if (cell.holiday) {
                    <div class="badge holiday">{{ cell.holiday.name }}</div>
                  }
                  @for (entry of cell.entries; track entry.id) {
                    <div class="badge" [class.pending]="entry.status === 'Pending'" [class.approved]="entry.status === 'Approved'">
                      {{ entry.employeeName }} · {{ entry.leaveType | leaveType }}@if (entry.halfDay !== 'Full') { ({{ entry.halfDay | t }}) }
                    </div>
                  }
                </div>
              }
            </div>
          }
        </mat-card-content>
      </mat-card>
    </section>
  `,
  styles: `
    .header-row {
      display: flex;
      justify-content: space-between;
      align-items: center;
      flex-wrap: wrap;
      gap: 12px;
    }

    .month-nav {
      display: flex;
      align-items: center;
      gap: 8px;
    }

    .weekdays,
    .calendar-grid {
      display: grid;
      grid-template-columns: repeat(7, minmax(0, 1fr));
      gap: 6px;
    }

    .weekdays {
      margin-bottom: 8px;
      font-weight: 600;
      text-align: center;
    }

    .cell {
      min-height: 92px;
      padding: 6px;
      border: 1px solid var(--mat-sys-outline-variant);
      border-radius: 8px;
      display: flex;
      flex-direction: column;
      gap: 4px;
    }

    .cell.out {
      border-color: transparent;
    }

    .cell.weekend {
      background: var(--mat-sys-surface-container-low);
    }

    .day-number {
      font-size: 0.85rem;
      font-weight: 600;
    }

    .cell.out .day-number {
      font-weight: 400;
      color: var(--mat-sys-on-surface-variant);
    }

    .badge {
      font-size: 0.75rem;
      padding: 2px 6px;
      border-radius: 4px;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }

    .badge.holiday {
      background: var(--mat-sys-tertiary-container);
      color: var(--mat-sys-on-tertiary-container);
    }

    .badge.approved {
      background: var(--mat-sys-primary-container);
      color: var(--mat-sys-on-primary-container);
    }

    .badge.pending {
      background: var(--mat-sys-secondary-container);
      color: var(--mat-sys-on-secondary-container);
    }
  `
})
export class TeamCalendarComponent implements OnInit {
  private readonly i18n = inject(I18nStore);
  private readonly http = inject(HttpClient);
  private readonly snackBar = inject(MatSnackBar);
  readonly weekdays = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'] as const;
  readonly currentMonth = signal(new Date(new Date().getFullYear(), new Date().getMonth(), 1));
  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly data = signal<TeamCalendarResponse>({ entries: [], holidays: [] });

  readonly monthLabel = computed(() =>
    new Intl.DateTimeFormat(LOCALES[this.i18n.lang()], { month: 'long', year: 'numeric' }).format(this.currentMonth())
  );

  readonly cells = computed<CalendarCell[]>(() => {
    const monthStart = this.currentMonth();
    const year = monthStart.getFullYear();
    const month = monthStart.getMonth();
    const firstWeekday = (monthStart.getDay() + 6) % 7; // Monday = 0
    const gridStart = new Date(year, month, 1 - firstWeekday);
    const { entries, holidays } = this.data();
    const holidayMap = new Map(holidays.map((h) => [h.date, h]));

    return Array.from({ length: 42 }, (_, idx) => {
      const dateObj = new Date(gridStart.getFullYear(), gridStart.getMonth(), gridStart.getDate() + idx);
      const date = toDateOnly(dateObj);
      const dayOfWeek = dateObj.getDay();
      return {
        date,
        day: dateObj.getDate(),
        inMonth: dateObj.getMonth() === month,
        isWeekend: dayOfWeek === 0 || dayOfWeek === 6,
        holiday: holidayMap.get(date),
        entries: entries.filter((e) => e.startDate <= date && date <= e.endDate)
      };
    });
  });

  ngOnInit(): void {
    void this.load();
  }

  @HostListener('keydown.arrowleft')
  onPrevKey(): void {
    this.shiftMonth(-1);
  }

  @HostListener('keydown.arrowright')
  onNextKey(): void {
    this.shiftMonth(1);
  }

  shiftMonth(delta: number): void {
    const cur = this.currentMonth();
    this.currentMonth.set(new Date(cur.getFullYear(), cur.getMonth() + delta, 1));
    void this.load();
  }

  async copyIcalLink(): Promise<void> {
    try {
      const res = await firstValueFrom(
        this.http.get<ApiResponse<CalendarFeedToken>>(`${API_BASE_URL}/api/team/calendar/feed-token`)
      );
      if (res.data) {
        const fullUrl = `${window.location.origin}${res.data.feedPath}${this.i18n.lang() === 'th' ? '&lang=th' : ''}`;
        await navigator.clipboard?.writeText(fullUrl).catch(() => undefined);
        this.snackBar.open(this.i18n.t('iCal feed URL ready: {path}', { path: res.data.feedPath }), this.i18n.t('Close'), { duration: 4500 });
      }
    } catch {
      this.snackBar.open(this.i18n.t('Could not load iCal feed URL'), this.i18n.t('Close'), { duration: 2500 });
    }
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.failed.set(false);
    const monthStart = this.currentMonth();
    const from = new Date(monthStart.getFullYear(), monthStart.getMonth(), -6);
    const to = new Date(monthStart.getFullYear(), monthStart.getMonth() + 1, 7);
    try {
      const res = await firstValueFrom(
        this.http.get<ApiResponse<TeamCalendarResponse>>(`${API_BASE_URL}/api/team/calendar`, {
          params: { from: toDateOnly(from), to: toDateOnly(to) }
        })
      );
      this.data.set(res.data ?? { entries: [], holidays: [] });
    } catch {
      this.failed.set(true);
    } finally {
      this.loading.set(false);
    }
  }
}
