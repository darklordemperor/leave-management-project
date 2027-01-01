import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatSnackBar } from '@angular/material/snack-bar';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { LeaveTypeStore } from '../core/leave-type.store';
import { LeaveTypeRules } from '../core/models';
import { LeaveTypesComponent } from './leave-types.component';

const URL = `${API_BASE_URL}/api/leave-types`;
const study: LeaveTypeRules = {
  name: 'Study', thaiName: 'ลาเรียน', defaultDays: 5, minNoticeDays: 7, attachmentThresholdDays: 0,
  countsForTeamLimit: true, isActive: true, builtIn: false
};

describe('LeaveTypesComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [LeaveTypesComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
    localStorage.clear();
  });

  async function open() {
    const fixture = TestBed.createComponent(LeaveTypesComponent);
    fixture.detectChanges();
    httpMock.expectOne(URL).flush({ success: true, data: [...TestBed.inject(LeaveTypeStore).types(), study] });
    await vi.waitFor(() => expect(TestBed.inject(LeaveTypeStore).find('Study')).toBeDefined());
    await fixture.whenStable();
    return fixture;
  }

  it('adds a type without a balance when the days are empty', async () => {
    const fixture = await open();
    fixture.componentInstance.form.patchValue({ name: 'Unpaid', thaiName: 'ลาไม่รับค่าจ้าง' });
    const saved = fixture.componentInstance.save();

    const request = httpMock.expectOne({ url: URL, method: 'POST' });
    expect(request.request.body).toEqual({
      name: 'Unpaid', thaiName: 'ลาไม่รับค่าจ้าง', defaultDays: null, minNoticeDays: 0, attachmentThresholdDays: 0, countsForTeamLimit: true
    });
    request.flush({ success: true, data: null });
    await vi.waitFor(() => httpMock.expectOne({ url: URL, method: 'GET' }).flush({ success: true, data: [study] }));
    await saved;
    expect(TestBed.inject(LeaveTypeStore).types()).toEqual([study]);
  });

  it('only changes the types of HR, keeps the name, and shows why it was refused', async () => {
    const fixture = await open();
    const page: HTMLElement = fixture.nativeElement;
    const edit = page.querySelectorAll<HTMLButtonElement>('td button');
    expect(edit).toHaveLength(1);
    edit[0].click();
    await fixture.whenStable();
    expect(fixture.componentInstance.form.controls.name.disabled).toBe(true);
    fixture.componentInstance.form.patchValue({ isActive: false });

    const message = vi.spyOn(fixture.debugElement.injector.get(MatSnackBar), 'open');
    const saved = fixture.componentInstance.save();
    const request = httpMock.expectOne({ url: `${URL}/Study`, method: 'PUT' });
    expect(request.request.body).toMatchObject({ defaultDays: 5, minNoticeDays: 7, isActive: false });
    request.flush({ success: false, message: 'Refused' }, { status: 409, statusText: 'Conflict' });
    await saved;
    expect(message).toHaveBeenCalledWith('Refused', 'Close', expect.anything());
    expect(fixture.componentInstance.editing()).toEqual(study);
  });

  it('gives other pages the Thai name', async () => {
    const fixture = await open();
    const i18n = TestBed.inject(I18nStore);
    i18n.toggle();
    await fixture.whenStable();
    expect(fixture.nativeElement.textContent).toContain('ลาเรียน');
    expect(i18n.fromApi('Employee submitted Study leave from 2027-01-18 to 2027-01-19.')).toContain('พนักงานขอลาเรียน');
    expect(i18n.leaveType('Away')).not.toBe('Away');
  });
});
