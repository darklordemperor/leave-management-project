import { inject, Pipe, PipeTransform } from '@angular/core';
import { I18nStore } from '../core/i18n.store';
import { LeaveRequest } from '../core/models';
import { formatPeriod } from './date-only';

@Pipe({ name: 'leavePeriod', pure: false })
export class LeavePeriodPipe implements PipeTransform {
  private readonly i18n = inject(I18nStore);

  transform({ startDate, endDate }: Pick<LeaveRequest, 'startDate' | 'endDate'>): string {
    return formatPeriod(startDate, endDate, this.i18n.lang());
  }
}
