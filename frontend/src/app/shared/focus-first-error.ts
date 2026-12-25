/** After a submit that did nothing: the first field that needs a correction. The fields explain themselves. */
export function focusFirstError(submit: Event): void {
  (submit.target as HTMLElement).querySelector<HTMLElement>('[formControlName].ng-invalid')?.focus();
}
