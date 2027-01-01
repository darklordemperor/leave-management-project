import { inject, Pipe, PipeTransform } from '@angular/core';
import { I18nStore } from '../core/i18n.store';

/** The name of a leave type in the language of the user: `{{ 'Annual' | leaveType }}`. Not pure, like the pipe `t`. */
@Pipe({ name: 'leaveType', pure: false })
export class LeaveTypeNamePipe implements PipeTransform {
  private readonly i18n = inject(I18nStore);

  transform(name: string): string {
    return this.i18n.leaveType(name);
  }
}
