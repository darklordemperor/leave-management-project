import { booleanAttribute, Component, computed, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { LeaveType } from '../core/models';
import { LeaveTypeNamePipe } from './leave-type-name.pipe';

const ICONS: Partial<Record<LeaveType, string>> = { Annual: 'beach_access', Sick: 'medical_services', Personal: 'person' };

/** Icon and name of a leave type in its own color, or only the icon next to a text that has the name already. */
@Component({
  selector: 'app-leave-type',
  imports: [MatIconModule, LeaveTypeNamePipe],
  template: `
    <mat-icon aria-hidden="true">{{ icon() }}</mat-icon>
    @if (!iconOnly()) {
      {{ type() | leaveType }}
    }
  `,
  host: { '[class]': 'icon()', '[class.icon-only]': 'iconOnly()' },
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      padding: 4px 12px 4px 8px;
      border-radius: 999px;
      background: var(--mat-sys-secondary-container);
      color: var(--mat-sys-on-secondary-container);
      font-weight: 500;
      white-space: nowrap;
    }

    :host(.icon-only) {
      padding: 10px;
    }

    mat-icon {
      width: 20px;
      height: 20px;
      font-size: 20px;
    }

    :host(.beach_access) {
      background: #d8f3ee;
      color: #00574b;
    }

    :host(.medical_services) {
      background: #fde2ec;
      color: #93104a;
    }

    :host(.person) {
      background: #ece4fb;
      color: #51309c;
    }
  `
})
export class LeaveTypeComponent {
  readonly type = input.required<LeaveType>();
  readonly iconOnly = input(false, { transform: booleanAttribute });
  /** Types that HR added share one, and the neutral color. */
  readonly icon = computed(() => ICONS[this.type()] ?? 'event_note');
}
