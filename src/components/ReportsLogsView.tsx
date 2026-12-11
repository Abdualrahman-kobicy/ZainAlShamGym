import React, { useMemo, useState } from 'react';
import {
  AttendanceLog,
  AttendanceStatus,
  Member,
  Payment,
  PaymentMethod,
} from '../domain/types';
import {
  computeRevenueSummary,
  filterAttendanceLogs,
  filterPayments,
  formatCurrency,
  formatDateTime,
  formatNumber,
  getAttendanceStatusArabic,
  getPaymentMethodArabic,
  isRepeatEntryNote,
} from '../domain/gymLogic';

interface ReportsLogsViewProps {
  members: Member[];
  attendanceLogs: AttendanceLog[];
  payments: Payment[];
  todayIso: string;
}

type ReportsTab = 'attendance' | 'payments';

export const ReportsLogsView: React.FC<ReportsLogsViewProps> = ({
  members,
  attendanceLogs,
  payments,
  todayIso,
}) => {
  const firstOfMonth = `${todayIso.slice(0, 7)}-01`;
  const [fromDate, setFromDate] = useState(firstOfMonth);
  const [toDate, setToDate] = useState(todayIso);
  const [activeTab, setActiveTab] = useState<ReportsTab>('attendance');
  const [statusFilter, setStatusFilter] = useState<string>('ALL');
  const [noteSearch, setNoteSearch] = useState('');

  const filteredLogs = useMemo(
    () =>
      filterAttendanceLogs(
        attendanceLogs,
        members,
        fromDate,
        toDate,
        statusFilter === 'ALL' ? null : (statusFilter as AttendanceStatus),
        noteSearch
      ),
    [attendanceLogs, members, fromDate, toDate, statusFilter, noteSearch]
  );

  const filteredPayments = useMemo(
    () => filterPayments(payments, members, fromDate, toDate),
    [payments, members, fromDate, toDate]
  );

  const revenueSummary = useMemo(
    () => computeRevenueSummary(payments, fromDate, toDate, todayIso),
    [payments, fromDate, toDate, todayIso]
  );

  const allowedCount = useMemo(
    () => filteredLogs.filter((l) => l.status === AttendanceStatus.Allowed).length,
    [filteredLogs]
  );
  const deniedCount = filteredLogs.length - allowedCount;

  const setTodayRange = () => {
    setFromDate(todayIso);
    setToDate(todayIso);
  };

  const setThisMonthRange = () => {
    setFromDate(firstOfMonth);
    setToDate(todayIso);
  };

  const setAllTimeRange = () => {
    setFromDate('2020-01-01');
    setToDate(todayIso);
  };

  return (
    <div className="flex flex-col gap-3.5 h-full">
      {/* DATE RANGE & QUICK FILTERS */}
      <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-3.5 flex flex-wrap items-center justify-between gap-3">
        <h2 className="text-xl font-bold text-[#F59E0B]">السجل المالي وسجل الدخول</h2>

        <div className="flex flex-wrap items-center gap-2.5">
          <label className="flex items-center gap-2 text-sm text-[#94A3B8]">
            <span>من تاريخ:</span>
            <input
              type="date"
              value={fromDate}
              onChange={(e) => e.target.value && setFromDate(e.target.value)}
              className="h-9 rounded-lg border border-[#334155] bg-white px-2.5 text-sm font-bold text-[#0F172A] focus:border-[#F59E0B] focus:outline-none"
              dir="ltr"
            />
          </label>

          <label className="flex items-center gap-2 text-sm text-[#94A3B8]">
            <span>إلى تاريخ:</span>
            <input
              type="date"
              value={toDate}
              onChange={(e) => e.target.value && setToDate(e.target.value)}
              className="h-9 rounded-lg border border-[#334155] bg-white px-2.5 text-sm font-bold text-[#0F172A] focus:border-[#F59E0B] focus:outline-none"
              dir="ltr"
            />
          </label>

          <div className="flex items-center gap-1.5">
            <button
              type="button"
              onClick={setTodayRange}
              className="rounded-[10px] border border-[#334155] bg-[#273549] px-3 py-1.5 text-xs font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
            >
              اليوم
            </button>
            <button
              type="button"
              onClick={setThisMonthRange}
              className="rounded-[10px] border border-[#334155] bg-[#273549] px-3 py-1.5 text-xs font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
            >
              هذا الشهر
            </button>
            <button
              type="button"
              onClick={setAllTimeRange}
              className="rounded-[10px] border border-[#334155] bg-[#273549] px-3 py-1.5 text-xs font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
            >
              الكل
            </button>
          </div>
        </div>
      </div>

      {/* REVENUE & ATTENDANCE SUMMARY CARDS (6 cards matching ReportsLogsView.xaml) */}
      <div className="grid grid-cols-2 md:grid-cols-3 xl:grid-cols-6 gap-2.5">
        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-3.5">
          <p className="text-xs text-[#94A3B8]">إجمالي إيرادات اليوم</p>
          <p className="mt-1.5 text-lg font-bold text-[#22C55E]">
            {formatCurrency(revenueSummary.todayRevenue)}
          </p>
        </div>

        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-3.5">
          <p className="text-xs text-[#94A3B8]">إجمالي إيرادات الشهر</p>
          <p className="mt-1.5 text-lg font-bold text-[#F59E0B]">
            {formatCurrency(revenueSummary.monthRevenue)}
          </p>
        </div>

        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-3.5">
          <p className="text-xs text-[#94A3B8]">إجمالي الفترة المحددة</p>
          <p className="mt-1.5 text-lg font-bold text-[#38BDF8]">
            {formatCurrency(revenueSummary.filteredPeriodRevenue)}
          </p>
          <p className="mt-0.5 text-[11px] text-[#64748B]">
            عدد الدفعات: {revenueSummary.transactionCount}
          </p>
        </div>

        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-3.5">
          <p className="text-xs font-semibold text-[#94A3B8]">نقدي</p>
          <p className="mt-1.5 text-lg font-bold text-[#E2E8F0]">
            {formatCurrency(revenueSummary.cashRevenue)}
          </p>
          <p className="mt-0.5 text-[11px] text-[#64748B]">ضمن الفترة</p>
        </div>

        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-3.5">
          <p className="text-xs font-semibold text-[#94A3B8]">إلكتروني</p>
          <p className="mt-1.5 text-lg font-bold text-[#3B82F6]">
            {formatCurrency(revenueSummary.electronicRevenue)}
          </p>
          <p className="mt-0.5 text-[11px] text-[#64748B]">ضمن الفترة</p>
        </div>

        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-3.5">
          <p className="text-xs text-[#94A3B8]">ملخص البصمات بالفترة</p>
          <p className="mt-1.5 text-base font-bold text-[#F8FAFC]">
            إجمالي الحركات: {filteredLogs.length}
          </p>
          <div className="mt-1 flex items-center gap-3 text-xs">
            <span className="text-[#4ADE80]">مسموح: {allowedCount}</span>
            <span className="text-[#F87171]">ممنوع: {deniedCount}</span>
          </div>
        </div>
      </div>

      {/* TAB BUTTONS */}
      <div className="flex items-center gap-2" role="tablist">
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'attendance'}
          onClick={() => setActiveTab('attendance')}
          className={`rounded-[10px] border px-5 py-2.5 text-sm cursor-pointer ${
            activeTab === 'attendance'
              ? 'border-[#F59E0B] bg-[#F59E0B] text-[#0F172A] font-bold'
              : 'border-[#334155] bg-[#0F172A] text-[#94A3B8] font-semibold hover:bg-[#273549] hover:text-[#F8FAFC]'
          }`}
        >
          سجل الدخول والبصمة
        </button>

        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'payments'}
          onClick={() => setActiveTab('payments')}
          className={`rounded-[10px] border px-5 py-2.5 text-sm cursor-pointer ${
            activeTab === 'payments'
              ? 'border-[#F59E0B] bg-[#F59E0B] text-[#0F172A] font-bold'
              : 'border-[#334155] bg-[#0F172A] text-[#94A3B8] font-semibold hover:bg-[#273549] hover:text-[#F8FAFC]'
          }`}
        >
          السجل المالي والمدفوعات
        </button>
      </div>

      {/* TAB CONTENT */}
      {activeTab === 'attendance' ? (
        <div className="flex-1 rounded-[14px] border border-[#334155] bg-[#1E293B] p-3.5 flex flex-col gap-3 overflow-hidden">
          <div className="flex flex-wrap items-center gap-4">
            <label className="flex items-center gap-2 text-sm text-[#94A3B8]">
              <span>تصفية حالة الدخول:</span>
              <select
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="h-9.5 rounded-[9px] border border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
              >
                <option value="ALL">كل الحالات</option>
                <option value={AttendanceStatus.Allowed}>مسموح بالدخول</option>
                <option value={AttendanceStatus.DeniedExpired}>ممنوع (اشتراك منتهي)</option>
                <option value={AttendanceStatus.DeniedInactive}>ممنوع (حساب مجمّد)</option>
              </select>
            </label>

            <label className="flex items-center gap-2 text-sm text-[#94A3B8] flex-1 min-w-[260px] max-w-md">
              <span className="shrink-0">بحث بالاسم أو الملاحظة:</span>
              <input
                type="text"
                value={noteSearch}
                onChange={(e) => setNoteSearch(e.target.value)}
                placeholder="بحث بالاسم أو الملاحظة (مثال: دخول ثاني)..."
                className="h-9.5 w-full rounded-[9px] border border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] placeholder-[#64748B] focus:border-[#F59E0B] focus:outline-none"
              />
            </label>
          </div>

          <div className="overflow-x-auto flex-1 rounded-xl border border-[#334155]">
            <table className="w-full text-right border-collapse min-w-[800px]">
              <thead>
                <tr className="bg-[#0F172A] border-b border-[#334155] text-[#F59E0B] text-[13px] font-bold">
                  <th className="py-3 px-3">وقت المسح</th>
                  <th className="py-3 px-3">اسم اللاعب</th>
                  <th className="py-3 px-3">رقم الجوال</th>
                  <th className="py-3 px-3">نوع الاشتراك</th>
                  <th className="py-3 px-3">الحالة</th>
                  <th className="py-3 px-3">تفاصيل النظام</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#293548] text-[13.5px]">
                {filteredLogs.length === 0 ? (
                  <tr>
                    <td colSpan={6} className="py-10 text-center text-[#94A3B8]">
                      لا توجد حركات دخول ضمن الفترة أو التصفية المحددة.
                    </td>
                  </tr>
                ) : (
                  filteredLogs.map((log, idx) => {
                    const repeat = isRepeatEntryNote(log.note);
                    const badgeStyle =
                      log.status === AttendanceStatus.DeniedExpired
                        ? 'bg-[#7F1D1D] border-transparent'
                        : log.status === AttendanceStatus.DeniedInactive
                          ? 'bg-[#7C2D12] border-[#F97316]'
                          : 'bg-[#14532D] border-transparent';

                    return (
                      <tr
                        key={log.id}
                        className={`${
                          idx % 2 === 1 ? 'bg-[#182234]' : 'bg-[#1E293B]'
                        } hover:bg-[#26354C]`}
                      >
                        <td className="py-3 px-3 text-[#CBD5E1]" dir="ltr">
                          {formatDateTime(log.scanTime, true)}
                        </td>
                        <td className="py-3 px-3 font-bold text-[#F8FAFC]">{log.memberName}</td>
                        <td className="py-3 px-3 text-[#E2E8F0]" dir="ltr">
                          {log.phoneNumber}
                        </td>
                        <td className="py-3 px-3 text-[#E2E8F0]">{log.subscriptionType}</td>
                        <td className="py-3 px-3">
                          <span
                            className={`inline-block rounded-lg border px-2.5 py-1 text-xs font-bold text-white ${badgeStyle}`}
                          >
                            {getAttendanceStatusArabic(log.status)}
                          </span>
                        </td>
                        <td
                          className={`py-3 px-3 ${
                            repeat ? 'text-[#F59E0B] font-bold' : 'text-[#94A3B8]'
                          }`}
                        >
                          {log.note ?? '—'}
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </div>
      ) : (
        <div className="flex-1 rounded-[14px] border border-[#334155] bg-[#1E293B] overflow-hidden flex flex-col">
          <div className="overflow-x-auto flex-1">
            <table className="w-full text-right border-collapse min-w-[880px]">
              <thead>
                <tr className="bg-[#0F172A] border-b border-[#334155] text-[#F59E0B] text-[13px] font-bold">
                  <th className="py-3 px-3 w-12">#</th>
                  <th className="py-3 px-3">تاريخ الدفعة</th>
                  <th className="py-3 px-3">اسم اللاعب</th>
                  <th className="py-3 px-3">رقم الجوال</th>
                  <th className="py-3 px-3">الباقة / الاشتراك</th>
                  <th className="py-3 px-3">المبلغ (ل.س)</th>
                  <th className="py-3 px-3">طريقة الدفع</th>
                  <th className="py-3 px-3">الانتهاء الجديد</th>
                  <th className="py-3 px-3">ملاحظة</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#293548] text-[13.5px]">
                {filteredPayments.length === 0 ? (
                  <tr>
                    <td colSpan={9} className="py-10 text-center text-[#94A3B8]">
                      لا توجد دفعات مالية ضمن الفترة المحددة.
                    </td>
                  </tr>
                ) : (
                  filteredPayments.map((payment, idx) => (
                    <tr
                      key={payment.id}
                      className={`${
                        idx % 2 === 1 ? 'bg-[#182234]' : 'bg-[#1E293B]'
                      } hover:bg-[#26354C]`}
                    >
                      <td className="py-3 px-3 text-[#94A3B8]">{payment.id}</td>
                      <td className="py-3 px-3 text-[#CBD5E1]" dir="ltr">
                        {formatDateTime(payment.paymentDate, false)}
                      </td>
                      <td className="py-3 px-3 font-bold text-[#F8FAFC]">{payment.memberName}</td>
                      <td className="py-3 px-3 text-[#E2E8F0]" dir="ltr">
                        {payment.phoneNumber}
                      </td>
                      <td className="py-3 px-3 text-[#E2E8F0]">{payment.subscriptionType}</td>
                      <td className="py-3 px-3 font-bold text-[#F8FAFC]">
                        {formatNumber(payment.amount)}
                      </td>
                      <td className="py-3 px-3">
                        <span
                          className={`inline-block rounded-lg px-2.5 py-1 text-xs font-bold text-white ${
                            payment.paymentMethod === PaymentMethod.Electronic
                              ? 'bg-[#3B82F6]'
                              : 'bg-[#334155]'
                          }`}
                        >
                          {getPaymentMethodArabic(payment.paymentMethod)}
                        </span>
                      </td>
                      <td className="py-3 px-3 text-[#CBD5E1]" dir="ltr">
                        {payment.newExpiryDate}
                      </td>
                      <td className="py-3 px-3 text-[#94A3B8]">
                        {payment.note?.trim() ? payment.note : '—'}
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  );
};
