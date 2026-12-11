import test from 'node:test';
import assert from 'node:assert/strict';
import {
  addDaysToIsoDate,
  buildRepeatEntryNotice,
  computeDashboardKpis,
  computeRenewalDates,
  computeRevenueSummary,
  filterAttendanceLogs,
  filterMembers,
  getMemberStatusArabic,
  getOverdueDays,
  getRemainingDays,
  isExpiringSoon,
  isRepeatEntryNote,
  isSubscriptionValid,
  isValidPhoneNumber,
  normalizeDigits,
} from './gymLogic';
import {
  AttendanceLog,
  AttendanceStatus,
  Member,
  MemberFilterStatus,
  Payment,
  PaymentMethod,
} from './types';

const TODAY = '2026-12-11';

function makeMember(overrides: Partial<Member>): Member {
  return {
    id: 1,
    fullName: 'أحمد العلي',
    phoneNumber: '0911223344',
    fingerprintTemplate: 'FP_1',
    registrationDate: '2026-11-01T10:00:00',
    subscriptionType: 'شهري (30 يوم)',
    subscriptionPrice: 150,
    startDate: '2026-11-20',
    expiryDate: '2026-12-20',
    isActive: true,
    createdAt: '2026-11-01T10:00:00',
    ...overrides,
  };
}

test('normalizeDigits converts Arabic-Indic and Extended Persian digits to ASCII', () => {
  assert.equal(normalizeDigits('٠٩١٢٣٤٥٦٧٨'), '0912345678');
  assert.equal(normalizeDigits('۱۵۰'), '150');
  assert.equal(isValidPhoneNumber('٠٩٣٣١١٢٢٣٣'), true);
  assert.equal(isValidPhoneNumber('123'), false);
  assert.equal(isValidPhoneNumber('+963933112233'), true);
});

test('member subscription validity, expiring soon, and overdue calculations match WPF rules', () => {
  const active = makeMember({ expiryDate: '2026-12-21' });
  const soon = makeMember({ id: 2, expiryDate: '2026-12-13' });
  const expired = makeMember({ id: 3, expiryDate: '2026-12-06' });
  const frozen = makeMember({ id: 4, expiryDate: '2026-12-30', isActive: false });

  assert.equal(isSubscriptionValid(active, TODAY), true);
  assert.equal(getRemainingDays(active, TODAY), 10);
  assert.equal(isExpiringSoon(active, TODAY), false);
  assert.equal(getMemberStatusArabic(active, TODAY), 'فعال');

  assert.equal(isExpiringSoon(soon, TODAY), true);
  assert.equal(getMemberStatusArabic(soon, TODAY), 'ينتهي خلال 2 يوم');

  assert.equal(isSubscriptionValid(expired, TODAY), false);
  assert.equal(getOverdueDays(expired, TODAY), 5);
  assert.equal(getMemberStatusArabic(expired, TODAY), 'منتهي منذ 5 يوم');

  assert.equal(isSubscriptionValid(frozen, TODAY), false);
  assert.equal(getMemberStatusArabic(frozen, TODAY), 'مجمّد / غير فعال');
});

test('computeRenewalDates extends existing valid expiry, or resets from today when expired', () => {
  const active = makeMember({ startDate: '2026-11-20', expiryDate: '2026-12-20' });
  const activeRenewal = computeRenewalDates(active, 30, TODAY);
  assert.equal(activeRenewal.newStartDate, '2026-11-20');
  assert.equal(activeRenewal.newExpiryDate, addDaysToIsoDate('2026-12-20', 30));

  const expired = makeMember({ startDate: '2026-10-01', expiryDate: '2026-11-01' });
  const expiredRenewal = computeRenewalDates(expired, 30, TODAY);
  assert.equal(expiredRenewal.newStartDate, TODAY);
  assert.equal(expiredRenewal.newExpiryDate, addDaysToIsoDate(TODAY, 30));
});

test('dashboard KPIs, member filtering, and repeat entry notices work accurately', () => {
  const members: Member[] = [
    makeMember({ id: 1, fullName: 'أحمد العلي', expiryDate: '2026-12-25' }),
    makeMember({ id: 2, fullName: 'خالد المنصور', expiryDate: '2026-12-12' }),
    makeMember({ id: 3, fullName: 'سامر الشامي', expiryDate: '2026-12-01' }),
  ];

  const logs: AttendanceLog[] = [
    {
      id: 1,
      memberId: 1,
      scanTime: `${TODAY}T09:15:00`,
      status: AttendanceStatus.Allowed,
      note: 'دخول مسموح (مطابقة 92)',
    },
    {
      id: 2,
      memberId: 1,
      scanTime: `${TODAY}T18:30:00`,
      status: AttendanceStatus.Allowed,
      note: 'دخول مسموح (مطابقة 90) — دخول ثاني لليوم',
    },
    {
      id: 3,
      memberId: 3,
      scanTime: `${TODAY}T19:00:00`,
      status: AttendanceStatus.DeniedExpired,
      note: 'دخول مرفوض - الاشتراك منتهي',
    },
  ];

  const kpis = computeDashboardKpis(members, logs, TODAY);
  assert.equal(kpis.todayCheckInsCount, 2);
  assert.equal(kpis.activeMembersCount, 2);
  assert.equal(kpis.expiredMembersCount, 1);
  assert.equal(kpis.expiringSoonCount, 1);

  assert.equal(filterMembers(members, '', MemberFilterStatus.Expired, TODAY).length, 1);
  assert.equal(filterMembers(members, 'خالد', MemberFilterStatus.All, TODAY).length, 1);

  const repeatLogs = filterAttendanceLogs(logs, members, TODAY, TODAY, null, 'دخول ثاني');
  assert.equal(repeatLogs.length, 1);
  assert.equal(isRepeatEntryNote(repeatLogs[0].note), true);
  assert.ok(buildRepeatEntryNotice(2, `${TODAY}T09:15:00`).includes('دخول ثاني لليوم'));
});

test('computeRevenueSummary separates today, month, filtered, cash, and electronic totals', () => {
  const payments: Payment[] = [
    {
      id: 1,
      memberId: 1,
      subscriptionType: 'شهري (30 يوم)',
      amount: 150,
      paymentDate: `${TODAY}T10:00:00`,
      previousExpiryDate: null,
      newExpiryDate: '2027-01-10',
      paymentMethod: PaymentMethod.Cash,
      note: null,
    },
    {
      id: 2,
      memberId: 2,
      subscriptionType: '3 أشهر (90 يوم)',
      amount: 400,
      paymentDate: '2026-12-02T14:00:00',
      previousExpiryDate: null,
      newExpiryDate: '2027-03-02',
      paymentMethod: PaymentMethod.Electronic,
      note: 'تحويل بنكي',
    },
  ];

  const summary = computeRevenueSummary(payments, '2026-12-01', TODAY, TODAY);
  assert.equal(summary.todayRevenue, 150);
  assert.equal(summary.monthRevenue, 550);
  assert.equal(summary.filteredPeriodRevenue, 550);
  assert.equal(summary.cashRevenue, 150);
  assert.equal(summary.electronicRevenue, 400);
  assert.equal(summary.transactionCount, 2);
});
