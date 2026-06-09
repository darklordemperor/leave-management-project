import { Directive, effect, inject, input, TemplateRef, ViewContainerRef } from '@angular/core';
import { AuthStore } from '../core/auth.store';
import { UserRole } from '../core/models';

@Directive({
  selector: '[appRoleVisible]'
})
export class RoleVisibleDirective {
  private readonly templateRef = inject(TemplateRef<unknown>);
  private readonly viewContainerRef = inject(ViewContainerRef);
  private readonly authStore = inject(AuthStore);
  private hasView = false;

  readonly appRoleVisible = input.required<UserRole[]>();

  constructor() {
    effect(() => {
      const allowed = this.appRoleVisible();
      const role = this.authStore.role();
      const shouldShow = !!role && allowed.includes(role);

      if (shouldShow && !this.hasView) {
        this.viewContainerRef.createEmbeddedView(this.templateRef);
        this.hasView = true;
      } else if (!shouldShow && this.hasView) {
        this.viewContainerRef.clear();
        this.hasView = false;
      }
    });
  }
}
