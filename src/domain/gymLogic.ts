import {
  AttendanceLog,
  AttendanceLogDetail,
  AttendanceStatus,
  DashboardKpis,
  Member,
  MemberFilterStatus,
  Payment,
  PaymentDetail,
  PaymentMethod,
  RevenueSummary,
} from './types';

export function toIsoDate(date: Date): string {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

export function parseIsoDate(dateStr: string): Date {
  const [y, m, d] = dateStr.slice(0, 10).split('-').map(Number);
  return new Date(y, (m || 1) - 1, d || 1);
}

export function addDaysToIsoDate(isoDate: string, days: number): string {
  const dt = parseIsoDate(isoDate);
  dt.setDate(dt.getDate() + days);
  return toIsoDate(dt);
}

export function diffDays(fromIsoDate: string, toIsoDateStr: string): number {
  const from = parseIsoDate(fromIsoDate);
  const to = parseIsoDate(toIsoDateStr);
  const msPerDay = 24 * 60 * 60 * 1000;
  return Math.round((to.getTime() - from.getTime()) / msPerDay);
}

export function formatDateTime(isoDateTime: string, includeSeconds = false): string {
  const dt = new Date(isoDateTime);
  if (Number.isNaN(dt.getTime())) {
    return isoDateTime;
  }
  const datePart = toIsoDate(dt);
  const hh = String(dt.getHours()).padStart(2, '0');
  const mm = String(dt.getMinutes()).padStart(2, '0');
  if (!includeSeconds) {
    return `${datePart} ${hh}:${mm}`;
  }
  const ss = String(dt.getSeconds()).padStart(2, '0');
  return `${datePart} ${hh}:${mm}:${ss}`;
}

export function formatArabicTime(date: Date): string {
  let hour12 = date.getHours() % 12;
  if (hour12 === 0) hour12 = 12;
  const period = date.getHours() < 12 ? 'ص' : 'م';
  const hh = String(hour12).padStart(2, '0');
  const mm = String(date.getMinutes()).padStart(2, '0');
  return `${hh}:${mm} ${period}`;
}

export function formatNumber(value: number): string {
  return new Intl.NumberFormat('en-US', { maximumFractionDigits: 0 }).format(Math.round(value));
}

export function formatCurrency(value: number): string {
  return `${formatNumber(value)} ل.س`;
}

export function normalizeDigits(input: string): string {
  if (!input) return '';
  let result = '';
  for (let i = 0; i < input.length; i++) {
    const code = input.charCodeAt(i);
    if (code >= 0x0660 && code <= 0x0669) {
      result += String.fromCharCode(48 + (code - 0x0660));
    } else if (code >= 0x06f0 && code <= 0x06f9) {
      result += String.fromCharCode(48 + (code - 0x06f0));
    } else {
      result += input[i];
    }
  }
  return result;
}

export function isValidPhoneNumber(phone: string): boolean {
  const trimmed = normalizeDigits(phone).trim();
  if (!trimmed) return false;
  const digitsOnly = trimmed.startsWith('+') ? trimmed.slice(1) : trimmed;
  return digitsOnly.length >= 7 && digitsOnly.length <= 15 && /^\d+$/.test(digitsOnly);
}

export function isSubscriptionValid(member: Member, todayIso: string): boolean {
  return member.isActive && diffDays(todayIso, member.expiryDate) >= 0;
}

export function getRemainingDays(member: Member, todayIso: string): number {
  const diff = diffDays(todayIso, member.expiryDate);
  return diff >= 0 ? diff : 0;
}

export function getOverdueDays(member: Member, todayIso: string): number {
  const diff = diffDays(member.expiryDate, todayIso);
  return diff > 0 ? diff : 0;
}

export function isExpiringSoon(member: Member, todayIso: string): boolean {
  return isSubscriptionValid(member, todayIso) && getRemainingDays(member, todayIso) <= 3;
}

export function getMemberStatusArabic(member: Member, todayIso: string): string {
  if (!member.isActive) {
    return 'مجمّد / غير فعال';
  }
  if (isSubscriptionValid(member, todayIso)) {
    const remaining = getRemainingDays(member, todayIso);
    if (remaining <= 3) {
      return `ينتهي خلال ${remaining} يوم`;
    }
    return 'فعال';
  }
  return `منتهي منذ ${getOverdueDays(member, todayIso)} يوم`;
}

export function getMemberDaysSummary(member: Member, todayIso: string): string {
  if (!member.isActive) {
    return 'مجمّد';
  }
  if (isSubscriptionValid(member, todayIso)) {
    return `متبقي ${getRemainingDays(member, todayIso)} يوم`;
  }
  return `متأخر ${getOverdueDays(member, todayIso)} يوم`;
}

export function getAttendanceStatusArabic(status: AttendanceStatus): string {
  switch (status) {
    case AttendanceStatus.Allowed:
      return 'مسموح بالدخول';
    case AttendanceStatus.DeniedExpired:
      return 'ممنوع (اشتراك منتهي)';
    case AttendanceStatus.DeniedInactive:
      return 'ممنوع (حساب مجمّد)';
    default:
      return 'غير معروف';
  }
}

export function getPaymentMethodArabic(method: PaymentMethod): string {
  return method === PaymentMethod.Electronic ? 'إلكتروني' : 'نقدي';
}

export function computeRenewalDates(
  member: Member,
  durationDays: number,
  todayIso: string
): { newStartDate: string; newExpiryDate: string } {
  if (isSubscriptionValid(member, todayIso)) {
    return {
      newStartDate: member.startDate,
      newExpiryDate: addDaysToIsoDate(member.expiryDate, durationDays),
    };
  }
  return {
    newStartDate: todayIso,
    newExpiryDate: addDaysToIsoDate(todayIso, durationDays),
  };
}

export function buildRepeatVisitLabel(visitNumber: number): string {
  if (visitNumber === 2) return 'دخول ثاني لليوم';
  if (visitNumber === 3) return 'دخول ثالث لليوم';
  return `دخول رقم ${visitNumber} لليوم`;
}

export function buildRepeatEntryNotice(visitNumber: number, lastEntryIso?: string | null): string {
  const label = buildRepeatVisitLabel(visitNumber);
  if (!lastEntryIso) return label;
  const dt = new Date(lastEntryIso);
  if (Number.isNaN(dt.getTime())) return label;
  return `${label} — آخر دخول الساعة ${formatArabicTime(dt)}`;
}

export function isRepeatEntryNote(note: string | null | undefined): boolean {
  if (!note) return false;
  return (
    note.includes('دخول ثاني لليوم') ||
    note.includes('دخول ثالث لليوم') ||
    (note.includes('دخول رقم ') && note.includes(' لليوم'))
  );
}

export function computeDashboardKpis(
  members: Member[],
  attendanceLogs: AttendanceLog[],
  todayIso: string
): DashboardKpis {
  let activeMembersCount = 0;
  let expiredMembersCount = 0;
  let expiringSoonCount = 0;

  for (const m of members) {
    if (isSubscriptionValid(m, todayIso)) {
      activeMembersCount++;
      if (isExpiringSoon(m, todayIso)) {
        expiringSoonCount++;
      }
    } else {
      expiredMembersCount++;
    }
  }

  const todayCheckInsCount = attendanceLogs.filter(
    (log) => log.status === AttendanceStatus.Allowed && log.scanTime.slice(0, 10) === todayIso
  ).length;

  return {
    todayCheckInsCount,
    activeMembersCount,
    expiredMembersCount,
    expiringSoonCount,
  };
}

export function filterMembers(
  members: Member[],
  searchTerm: string,
  filter: MemberFilterStatus,
  todayIso: string
): Member[] {
  const query = normalizeDigits(searchTerm).trim().toLowerCase();
  return members
    .filter((m) => {
      if (filter === MemberFilterStatus.Active && !isSubscriptionValid(m, todayIso)) {
        return false;
      }
      if (filter === MemberFilterStatus.Expired && isSubscriptionValid(m, todayIso)) {
        return false;
      }
      if (filter === MemberFilterStatus.ExpiringSoon && !isExpiringSoon(m, todayIso)) {
        return false;
      }
      if (!query) return true;
      const nameMatch = m.fullName.toLowerCase().includes(query);
      const phoneMatch = normalizeDigits(m.phoneNumber).toLowerCase().includes(query);
      return nameMatch || phoneMatch;
    })
    .sort((a, b) => b.id - a.id);
}

export function filterAttendanceLogs(
  logs: AttendanceLog[],
  members: Member[],
  fromDate: string,
  toDate: string,
  statusFilter: AttendanceStatus | null,
  noteOrNameQuery: string
): AttendanceLogDetail[] {
  const effectiveFrom = fromDate <= toDate ? fromDate : toDate;
  const effectiveTo = toDate >= fromDate ? toDate : fromDate;
  const memberMap = new Map(members.map((m) => [m.id, m]));
  const query = noteOrNameQuery.trim().toLowerCase();

  return logs
    .map((log): AttendanceLogDetail | null => {
      const dateStr = log.scanTime.slice(0, 10);
      if (dateStr < effectiveFrom || dateStr > effectiveTo) return null;
      if (statusFilter && log.status !== statusFilter) return null;

      const member = memberMap.get(log.memberId);
      const detail: AttendanceLogDetail = {
        ...log,
        memberName: member?.fullName ?? `لاعب #${log.memberId}`,
        phoneNumber: member?.phoneNumber ?? '—',
        subscriptionType: member?.subscriptionType ?? '—',
        expiryDate: member?.expiryDate ?? '—',
      };

      if (query) {
        const matchesName = detail.memberName.toLowerCase().includes(query);
        const matchesPhone = detail.phoneNumber.toLowerCase().includes(query);
        const matchesNote = (detail.note ?? '').toLowerCase().includes(query);
        if (!matchesName && !matchesPhone && !matchesNote) return null;
      }

      return detail;
    })
    .filter((item): item is AttendanceLogDetail => item !== null)
    .sort((a, b) => b.scanTime.localeCompare(a.scanTime));
}

export function filterPayments(
  payments: Payment[],
  members: Member[],
  fromDate: string,
  toDate: string
): PaymentDetail[] {
  const effectiveFrom = fromDate <= toDate ? fromDate : toDate;
  const effectiveTo = toDate >= fromDate ? toDate : fromDate;
  const memberMap = new Map(members.map((m) => [m.id, m]));

  return payments
    .filter((p) => {
      const dateStr = p.paymentDate.slice(0, 10);
      return dateStr >= effectiveFrom && dateStr <= effectiveTo;
    })
    .map((p) => {
      const member = memberMap.get(p.memberId);
      return {
        ...p,
        memberName: member?.fullName ?? `لاعب #${p.memberId}`,
        phoneNumber: member?.phoneNumber ?? '—',
      };
    })
    .sort((a, b) => b.paymentDate.localeCompare(a.paymentDate));
}

export function computeRevenueSummary(
  payments: Payment[],
  fromDate: string,
  toDate: string,
  todayIso: string
): RevenueSummary {
  const effectiveFrom = fromDate <= toDate ? fromDate : toDate;
  const effectiveTo = toDate >= fromDate ? toDate : fromDate;
  const monthPrefix = todayIso.slice(0, 7);

  let todayRevenue = 0;
  let monthRevenue = 0;
  let filteredPeriodRevenue = 0;
  let cashRevenue = 0;
  let electronicRevenue = 0;
  let transactionCount = 0;

  for (const p of payments) {
    const pDate = p.paymentDate.slice(0, 10);
    if (pDate === todayIso) {
      todayRevenue += p.amount;
    }
    if (pDate.startsWith(monthPrefix)) {
      monthRevenue += p.amount;
    }
    if (pDate >= effectiveFrom && pDate <= effectiveTo) {
      filteredPeriodRevenue += p.amount;
      transactionCount++;
      if (p.paymentMethod === PaymentMethod.Electronic) {
        electronicRevenue += p.amount;
      } else {
        cashRevenue += p.amount;
      }
    }
  }

  return {
    todayRevenue,
    monthRevenue,
    filteredPeriodRevenue,
    cashRevenue,
    electronicRevenue,
    transactionCount,
  };
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  if (kb < 1024) return `${kb.toFixed(1)} KB`;
  return `${(kb / 1024).toFixed(2)} MB`;
}
