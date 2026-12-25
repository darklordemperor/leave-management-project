import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { RejectDialogComponent } from './reject-dialog.component';

describe('RejectDialogComponent', () => {
  it('counts the characters while typing and allows only reasons the API accepts', async () => {
    const close = vi.fn();
    const request = { employeeName: 'Anna Wong', startDate: '2027-02-01', endDate: '2027-02-01' };
    TestBed.configureTestingModule({
      providers: [{ provide: MatDialogRef, useValue: { close } }, { provide: MAT_DIALOG_DATA, useValue: request }]
    });
    const fixture = TestBed.createComponent(RejectDialogComponent);
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;
    const type = async (text: string) => {
      const field = page.querySelector('textarea')!;
      field.value = text;
      field.dispatchEvent(new Event('input'));
      await fixture.whenStable();
    };

    const reject = async () => {
      page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
      await fixture.whenStable();
    };

    expect(page.textContent).toContain('Anna Wong, 1 Feb 2027');
    expect(page.textContent).toContain('0 / 1000');

    await reject();
    expect(page.textContent).toContain('Reason must be at least 10 characters');
    expect(close).not.toHaveBeenCalled();

    await type('x'.repeat(1000));
    expect(page.textContent).toContain('1000 / 1000');
    expect(fixture.componentInstance.form.valid).toBe(true);

    await type('x'.repeat(1001));
    expect(fixture.componentInstance.form.valid).toBe(false);

    await type('Not enough people left');
    await reject();
    expect(close).toHaveBeenCalledWith('Not enough people left');
  });
});
