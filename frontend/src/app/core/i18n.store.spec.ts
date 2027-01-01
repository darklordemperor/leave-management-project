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
    ['This account has been deactivated.', 'บัญชีนี้ถูกปิดใช้งานแล้ว'],
    ['You cannot deactivate your own account.', 'ไม่สามารถปิดใช้งานบัญชีของตัวเองได้'],
    ['Leave Approved', TH_API['Leave Approved']],
    ['Something nobody translated', 'Something nobody translated']
  ])('translates %s', (text, expected) => {
    expect(thai().fromApi(text)).toBe(expected);
  });

  it('only makes the dates readable in English', () => {
    expect(TestBed.inject(I18nStore).fromApi('Too many people of your team are away on 2027-01-18'))
      .toBe('Too many people of your team are away on 18 Jan 2027');
  });
});
