import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatDialogRef } from '@angular/material/dialog';
import { AccountSettingsDialogComponent } from './account-settings-dialog.component';

describe('AccountSettingsDialogComponent', () => {
  it('wants the password only when the email address changes', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: MatDialogRef, useValue: {} }]
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(AccountSettingsDialogComponent);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    const url = '/api/notifications/preferences';
    http.expectOne(url).flush({ success: true, data: { emailEnabled: true, emailAddress: 'eli@example.com', language: 'en' } });
    const email = page.querySelector<HTMLInputElement>('input[type=email]')!;
    await vi.waitFor(() => expect(email.value).toBe('eli@example.com'));
    const save = async () => {
      page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
      await fixture.whenStable();
      return http.expectOne({ method: 'PUT', url });
    };

    await fixture.whenStable();
    expect(page.textContent).not.toContain('Needed to change the email address.');
    const unchanged = await save();
    expect(unchanged.request.body.currentPassword).toBeNull();
    unchanged.flush({ success: true, data: null });

    email.value = 'new@example.com';
    email.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    expect(page.textContent).toContain('Needed to change the email address.');
    fixture.componentInstance.prefForm.controls.currentPassword.setValue('Employee@123');
    await vi.waitFor(() => expect(fixture.componentInstance.savingPref()).toBe(false));
    await fixture.whenStable();
    const changed = await save();
    expect(changed.request.body).toMatchObject({ emailAddress: 'new@example.com', currentPassword: 'Employee@123' });
    changed.flush({ success: true, data: null });
    await vi.waitFor(() => expect(page.textContent).not.toContain('Needed to change the email address.'));
  });
});
