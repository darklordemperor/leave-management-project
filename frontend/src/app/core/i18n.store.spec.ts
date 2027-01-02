import { Component, inject } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { TranslatePipe } from '../shared/translate.pipe';
import { I18nStore } from './i18n.store';
import { TH, TH_API } from './i18n.th';

const placeholders = (text: string) => [...text.matchAll(/\{\w+\}/g)].map(([name]) => name).sort();

@Component({ imports: [TranslatePipe], template: `{{ 'Welcome, {name}' | t: { name: 'Ada' } }}` })
class Greeting {
  readonly i18n = inject(I18nStore);
}

describe('I18nStore', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  const thai = () => {
    const i18n = TestBed.inject(I18nStore);
    i18n.toggle();
    return i18n;
  };

  it('has Thai with the same values for every text', () => {
    for (const [english, translated] of Object.entries(TH)) {
      expect(translated.trim(), english).not.toBe('');
      expect(placeholders(translated), english).toEqual(placeholders(english));
    }
  });

  it('changes what is on the screen, the page language, and what the next visit starts with', async () => {
    const fixture = TestBed.createComponent(Greeting);
    await fixture.whenStable();
    expect(fixture.nativeElement.textContent).toBe('Welcome, Ada');

    fixture.componentInstance.i18n.toggle();
    await fixture.whenStable();
    expect(fixture.nativeElement.textContent).toBe('ยินดีต้อนรับ Ada');
    expect(document.documentElement.lang).toBe('th');

    TestBed.resetTestingModule();
    expect(TestBed.inject(I18nStore).lang()).toBe('th');
  });

  // Word for word what the backend writes. A text that changes there has to change here and in i18n.th.ts
  it.each([
    ['Your leave request from 2027-01-18 to 2027-01-19 has been approved.', 'คำขอลาของคุณวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 ได้รับอนุมัติแล้ว'],
    ['Your leave request from 2027-01-18 to 2027-01-19 was rejected: Too few\npeople', 'คำขอลาของคุณวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 ไม่ได้รับอนุมัติ: Too few\npeople'],
    ['Reminder: a pending Sick leave request from 2027-01-18 to 2027-01-18 is waiting for your review.', 'เตือน: มีคำขอลาป่วยวันที่ 18 ม.ค. 2027 ถึง 18 ม.ค. 2027 รอคุณพิจารณา'],
    ['Employee submitted Annual leave from 2027-01-18 to 2027-01-19.', 'พนักงานขอลาพักร้อนวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['HR admin updated Eli Employee balances to 7.5 annual and 5.0 sick days.', 'ฝ่ายบุคคลปรับวันลาคงเหลือของ Eli Employee เป็นพักร้อน 7.5 วัน และป่วย 5.0 วัน'],
    ['Too many people of your team are away on 2027-01-18', 'วันที่ 18 ม.ค. 2027 มีคนในทีมลาเต็มแล้ว'],
    ['Annual leave requires at least 3 days advance notice', 'ต้องแจ้งลาพักร้อนล่วงหน้าอย่างน้อย 3 วัน'],
    ['Sick leave requires at least 2 days advance notice', 'ต้องแจ้งลาป่วยล่วงหน้าอย่างน้อย 2 วัน'],
    ['Employee submitted Jury duty leave from 2027-01-18 to 2027-01-19.', 'พนักงานขอJury dutyวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['HR admin set the Annual leave balance of Eli Employee to 7.5 days.', 'ฝ่ายบุคคลปรับวันลาพักร้อนคงเหลือของ Eli Employee เป็น 7.5 วัน'],
    ['This leave needs an attachment before it can be approved', 'การลานี้ต้องแนบไฟล์ก่อนจึงจะอนุมัติได้'],
    ['This leave type exists already', 'มีประเภทการลานี้อยู่แล้ว'],
    ['Line 3: repeating events are not supported.', 'บรรทัดที่ 3: ไม่รองรับกิจกรรมที่เกิดซ้ำ'],
    ['Line 4: the name is missing or longer than 200 characters.', 'บรรทัดที่ 4: ไม่มีชื่อหรือชื่อยาวเกิน 200 ตัวอักษร'],
    ['Line 2: the date must look like YYYY-MM-DD and be between 2000 and 2100.', 'บรรทัดที่ 2: วันที่ต้องอยู่ในรูปแบบ YYYY-MM-DD (ปี ค.ศ. 2000 ถึง 2100)'],
    ['This account has been deactivated.', 'บัญชีนี้ถูกปิดใช้งานแล้ว'],
    ['You cannot deactivate your own account.', 'ไม่สามารถปิดใช้งานบัญชีของตัวเองได้'],
    ['This manager has a team. Choose the manager who takes it over.', 'ผู้จัดการคนนี้มีทีมอยู่ กรุณาเลือกผู้จัดการที่จะรับช่วงต่อ'],
    ['Leave that has started cannot be cancelled', 'ยกเลิกการลาที่เริ่มแล้วไม่ได้'],
    ['An employee asks to cancel approved Annual leave from 2027-01-18 to 2027-01-19.', 'พนักงานขอยกเลิกลาพักร้อนที่อนุมัติแล้ว วันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['Your approved leave from 2027-01-18 to 2027-01-19 has been cancelled, as you asked.', 'การลาที่อนุมัติแล้ววันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 ถูกยกเลิกตามที่คุณขอ'],
    ['Your leave from 2027-01-18 to 2027-01-19 was not cancelled and stays approved.', 'การลาวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 ไม่ถูกยกเลิก และยังคงได้รับอนุมัติ'],
    ['Employee asked to cancel approved Sick leave from 2027-01-18 to 2027-01-19.', 'พนักงานขอยกเลิกลาป่วยที่อนุมัติแล้ว วันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['Manager cancelled approved Annual leave from 2027-01-18 to 2027-01-19 for the employee.', 'ผู้จัดการยกเลิกลาพักร้อนที่อนุมัติแล้ว วันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 ตามที่พนักงานขอ'],
    ['Manager declined to cancel approved Annual leave from 2027-01-18 to 2027-01-19.', 'ผู้จัดการไม่ยกเลิกลาพักร้อนที่อนุมัติแล้ว วันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['HR admin deactivated the employee, which cancelled Annual leave from 2027-01-18 to 2027-01-19.', 'ฝ่ายบุคคลปิดใช้งานบัญชีพนักงาน จึงยกเลิกลาพักร้อนวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['HR admin deactivated the account eli.employee.', 'ฝ่ายบุคคลปิดใช้งานบัญชี eli.employee'],
    ['HR admin reactivated the account eli.employee.', 'ฝ่ายบุคคลเปิดใช้งานบัญชี eli.employee อีกครั้ง'],
    ['HR entered approved leave for you from 2027-01-18 to 2027-01-19.', 'ฝ่ายบุคคลบันทึกการลาที่อนุมัติแล้วให้คุณ วันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['HR cancelled the leave from 2027-01-18 to 2027-01-19 that HR had entered for you.', 'ฝ่ายบุคคลยกเลิกการลาวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 ที่เคยบันทึกให้คุณ'],
    ['Your leave from 2027-04-12 to 2027-04-16 costs 2.5 days less, because of a new public holiday.', 'การลาของคุณวันที่ 12 เม.ย. 2027 ถึง 16 เม.ย. 2027 ใช้วันลาน้อยลง 2.5 วัน เพราะมีวันหยุดเพิ่ม'],
    ['HR admin approved leave request from 2027-01-18 to 2027-01-19.', 'ฝ่ายบุคคลอนุมัติคำขอลาวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['HR admin recorded Sick leave from 2027-01-18 to 2027-01-19 for Eli Employee.', 'ฝ่ายบุคคลบันทึกลาป่วยวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 ให้ Eli Employee'],
    ['HR admin cancelled recorded Sick leave from 2027-01-18 to 2027-01-19 of Eli Employee.', 'ฝ่ายบุคคลยกเลิกลาป่วยที่บันทึกไว้ของ Eli Employee วันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['1 days less for Annual leave of Eli Employee from 2027-04-12 to 2027-04-16, because of a new public holiday.', 'คืนลาพักร้อน 1 วันให้ Eli Employee (วันที่ 12 เม.ย. 2027 ถึง 16 เม.ย. 2027) เพราะมีวันหยุดเพิ่ม'],
    ['HR admin changed the profile of Eli Old (Ops) to Eli New (Finance).', 'ฝ่ายบุคคลแก้ไขข้อมูลของ Eli Old (Ops) เป็น Eli New (Finance)'],
    ['HR admin added the public holiday Songkran on 2027-04-13.', 'ฝ่ายบุคคลเพิ่มวันหยุด Songkran วันที่ 13 เม.ย. 2027'],
    ['These people already booked more leave in that year than they would get: Eli Employee', 'บุคคลเหล่านี้จองวันลาของปีนั้นไว้มากกว่าที่จะได้รับ: Eli Employee'],
    ['This password is too easy to guess. Choose a less common one, such as a few words.', TH_API['This password is too easy to guess. Choose a less common one, such as a few words.']],
    ['The account eli.employee was closed after the last working day.', 'ปิดบัญชี eli.employee หลังวันทำงานวันสุดท้าย'],
    ['HR admin made Eli Employee a manager.', 'ฝ่ายบุคคลให้ Eli Employee เป็นผู้จัดการ'],
    ['HR admin set the last working day of Eli Employee to 2027-03-31.', 'ฝ่ายบุคคลกำหนดวันทำงานวันสุดท้ายของ Eli Employee เป็นวันที่ 31 มี.ค. 2027'],
    ['HR admin removed the last working day of Eli Employee.', 'ฝ่ายบุคคลนำวันทำงานวันสุดท้ายของ Eli Employee ออก'],
    ['HR admin changed the working days of Eli Employee from Monday, Tuesday to Monday.', 'ฝ่ายบุคคลเปลี่ยนวันทำงานของ Eli Employee จาก วันจันทร์, วันอังคาร เป็น วันจันทร์'],
    ['The last working day is before Annual leave of Eli Employee from 2027-04-12 to 2027-04-16, which was cancelled.', 'ยกเลิกลาพักร้อนของ Eli Employee วันที่ 12 เม.ย. 2027 ถึง 16 เม.ย. 2027 เพราะอยู่หลังวันทำงานวันสุดท้าย'],
    ['Sick leave of Eli Employee from 2027-04-12 to 2027-04-16 now ends on the last working day, 2027-04-13.', 'ลาป่วยของ Eli Employee วันที่ 12 เม.ย. 2027 ถึง 16 เม.ย. 2027 สิ้นสุดในวันทำงานวันสุดท้าย วันที่ 13 เม.ย. 2027'],
    ['Your leave from 2027-04-12 to 2027-04-16 was cancelled, because it is after your last working day.', 'การลาของคุณวันที่ 12 เม.ย. 2027 ถึง 16 เม.ย. 2027 ถูกยกเลิก เพราะอยู่หลังวันทำงานวันสุดท้าย'],
    ['Your leave from 2027-04-12 now ends on 2027-04-13, your last working day.', 'การลาของคุณตั้งแต่วันที่ 12 เม.ย. 2027 สิ้นสุดวันที่ 13 เม.ย. 2027 ซึ่งเป็นวันทำงานวันสุดท้าย'],
    ['Use 2.5 annual days of last year by 2027-03-31. They expire after that.', 'กรุณาใช้วันลาพักร้อนที่ยกมา 2.5 วันภายในวันที่ 31 มี.ค. 2027 หลังจากนั้นจะหมดอายุ'],
    ['The file has more than 500 people.', 'ไฟล์มีมากกว่า 500 คน'],
    ['The name needs 1 to 200 characters.', 'ชื่อต้องมี 1 ถึง 200 ตัวอักษร'],
    ['Choose 1 to 100 requests', 'เลือกได้ 1 ถึง 100 คำขอ'],
    ['The last HR admin cannot be deactivated.', TH_API['The last HR admin cannot be deactivated.']],
    ['There is no leave after the last working day', TH_API['There is no leave after the last working day']],
    ['Leave Approved', TH_API['Leave Approved']],
    ['Your manager approved your leave request from 2027-01-18 to 2027-01-19. HR has to approve it too.', 'ผู้จัดการอนุมัติคำขอลาของคุณวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 แล้ว และฝ่ายบุคคลต้องอนุมัติด้วย'],
    ['A manager approved Annual leave from 2027-01-18 to 2027-01-19. HR has to approve it too.', 'ผู้จัดการอนุมัติลาพักร้อนวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 แล้ว และฝ่ายบุคคลต้องอนุมัติด้วย'],
    ['Manager approved leave request from 2027-01-18 to 2027-01-19, which HR has to approve too.', 'ผู้จัดการอนุมัติคำขอลาวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027 ซึ่งฝ่ายบุคคลต้องอนุมัติด้วย'],
    ['There is a new comment on the leave request from 2027-01-18 to 2027-01-19.', 'มีความคิดเห็นใหม่ในคำขอลาวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['An employee asks for 0.5 days off for overtime on 2027-01-16.', 'พนักงานขอวันหยุดชดเชย 0.5 วัน สำหรับการทำงานวันที่ 16 ม.ค. 2027'],
    ['You get 1 days off for overtime on 2027-01-16. Take them by 2027-04-16.', 'คุณได้วันหยุดชดเชย 1 วัน จากการทำงานวันที่ 16 ม.ค. 2027 กรุณาใช้ภายในวันที่ 16 เม.ย. 2027'],
    ['Your overtime on 2027-01-16 was rejected: It was not agreed', 'คำขอวันหยุดชดเชยสำหรับวันที่ 16 ม.ค. 2027 ไม่ได้รับอนุมัติ: It was not agreed'],
    ['Manager approved 1 days off for overtime on 2027-01-16 of Eli Employee, until 2027-04-16.', 'ผู้จัดการอนุมัติวันหยุดชดเชย 1 วันให้ Eli Employee (ทำงานวันที่ 16 ม.ค. 2027) ใช้ได้ถึงวันที่ 16 เม.ย. 2027'],
    ['HR admin rejected 1 days off for overtime on 2027-01-16 of Mina Manager: Not agreed: no', 'ฝ่ายบุคคลไม่อนุมัติวันหยุดชดเชย 1 วันของ Mina Manager (ทำงานวันที่ 16 ม.ค. 2027): Not agreed: no'],
    ['HR admin renamed the department Ops to Operations.', 'ฝ่ายบุคคลเปลี่ยนชื่อแผนก Ops เป็น Operations'],
    ['HR admin blocked leave from 2027-12-20 to 2027-12-31 for everybody (Year end).', 'ฝ่ายบุคคลห้ามทุกคนลาวันที่ 20 ธ.ค. 2027 ถึง 31 ธ.ค. 2027 (Year end)'],
    ['HR admin allowed leave again from 2027-12-20 to 2027-12-31 for Finance (Year end).', 'ฝ่ายบุคคลให้แผนก Finance ลาวันที่ 20 ธ.ค. 2027 ถึง 31 ธ.ค. 2027 ได้อีกครั้ง (Year end)'],
    ['HR admin added the webhook Payroll to payroll.example.com.', 'ฝ่ายบุคคลเพิ่ม webhook Payroll ไปยัง payroll.example.com'],
    ['HR admin deleted the webhook Payroll.', 'ฝ่ายบุคคลลบ webhook Payroll'],
    ['The other system answered with 500', 'ระบบอื่นตอบกลับด้วยสถานะ 500'],
    ['There can be at most 10 webhooks', 'มี webhook ได้ไม่เกิน 10 รายการ'],
    ['The event failed again', TH_API['The event failed again']],
    ['Leave is not possible on 2027-12-24: Year end', 'ลาวันที่ 24 ธ.ค. 2027 ไม่ได้: Year end'],
    ['The overtime must be in the last 90 days', 'วันที่ทำงานล่วงเวลาต้องอยู่ใน 90 วันที่ผ่านมา'],
    ['HR admin added the API key Payroll.', 'ฝ่ายบุคคลเพิ่มคีย์ API Payroll'],
    ['There can be at most 20 keys', 'มีคีย์ได้ไม่เกิน 20 รายการ'],
    ['There can be at most 10 drafts', 'มีฉบับร่างได้ไม่เกิน 10 รายการ'],
    ['Eli Employee has no manager since the last working day of the manager.', 'Eli Employee ไม่มีผู้จัดการตั้งแต่วันทำงานวันสุดท้ายของผู้จัดการ'],
    ['HR admin deactivated the account, which cancelled Annual leave from 2027-01-18 to 2027-01-19.', 'ฝ่ายบุคคลปิดใช้งานบัญชีพนักงาน จึงยกเลิกลาพักร้อนวันที่ 18 ม.ค. 2027 ถึง 19 ม.ค. 2027'],
    ['HR admin added the leave type Jury duty: ลาเป็นลูกขุน, no balance, 3 days notice, file from 0.5 days, not in the team limit, active.', 'ฝ่ายบุคคลเพิ่มประเภทการลา Jury duty: ลาเป็นลูกขุน, ไม่จำกัดวัน, แจ้งล่วงหน้า 3 วัน, แนบไฟล์ตั้งแต่ 0.5 วัน, ไม่นับในจำนวนคนลาของทีม, ใช้งาน'],
    ['HR admin renamed the department Calendar to Ops.', 'ฝ่ายบุคคลเปลี่ยนชื่อแผนก Calendar เป็น Ops'],
    ['Something nobody translated', 'Something nobody translated']
  ])('translates %s', (text, expected) => {
    expect(thai().fromApi(text)).toBe(expected);
  });

  it('translates every part of the leave policy', () => {
    const policy = (parts: string) => `HR admin changed the leave policy from ${parts} to ${parts}.`;
    const first = '10 annual and 30 sick days, 3 days notice, file from 3 sick days, by month in the first year, '
      + 'carried-over days expire never, files kept forever, notifications kept 12 months, no extra days for service, '
      + 'fewer days for part-time staff, HR approves no leave too, overtime days valid for 90 days, activity log kept forever';
    const second = 'all days in the first year, carried-over days expire after 03-31, files kept 24 months, notifications kept forever, '
      + 'the same days for part-time staff, HR approves leave from 10 days too, activity log kept 36 months';
    const i18n = thai();
    expect(i18n.fromApi(policy(first)) + i18n.fromApi(policy(second))).not.toMatch(/[a-z]{2}/);
  });

  it('keeps how to write a date', () => {
    const text = 'Line 2: the date must look like YYYY-MM-DD and be between 2000 and 2100.';
    expect(TestBed.inject(I18nStore).fromApi(text)).toBe(text);
  });

  it('only makes the dates readable in English', () => {
    expect(TestBed.inject(I18nStore).fromApi('Too many people of your team are away on 2027-01-18'))
      .toBe('Too many people of your team are away on 18 Jan 2027');
  });
});
