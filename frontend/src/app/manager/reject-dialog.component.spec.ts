import { TestBed } from '@angular/core/testing';
import { MatDialogRef } from '@angular/material/dialog';
import { RejectDialogComponent } from './reject-dialog.component';

describe('RejectDialogComponent', () => {
  it('counts the characters while typing and allows only reasons the API accepts', async () => {
    TestBed.configureTestingModule({ providers: [{ provide: MatDialogRef, useValue: { close: () => undefined } }] });
    const fixture = TestBed.createComponent(RejectDialogComponent);
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;
    const type = async (text: string) => {
      const field = page.querySelector('textarea')!;
      field.value = text;
      field.dispatchEvent(new Event('input'));
      await fixture.whenStable();
    };

    expect(page.textContent).toContain('0 / 1000');

    await type('x'.repeat(1000));
    expect(page.textContent).toContain('1000 / 1000');
    expect(fixture.componentInstance.form.valid).toBe(true);

    await type('x'.repeat(1001));
    expect(fixture.componentInstance.form.valid).toBe(false);
  });
});
