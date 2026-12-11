import React, { useState } from 'react';
import {
  AlertCircle,
  Check,
  CheckCircle2,
  Clock,
  Fingerprint,
  RotateCcw,
  UserPlus,
  X,
  XCircle,
} from 'lucide-react';
import {
  CheckInVisualState,
  DashboardKpis,
  Member,
} from '../domain/types';
import {
  getMemberStatusArabic,
  isExpiringSoon,
  isSubscriptionValid,
} from '../domain/gymLogic';
import { FingerprintPreviewGraphic } from './FingerprintGraphic';

export interface ActiveScanDisplay {
  visualState: CheckInVisualState;
  primaryMessage: string;
  secondaryMessage: string;
  memberName: string;
  subscriptionType: string;
  expiryDateDisplay: string;
  daysMetricLabel: string;
  daysMetricValue: string;
  scanTimeDisplay: string;
  deniedMember: Member | null;
  isRepeatEntryToday: boolean;
  repeatEntryNotice: string | null;
  autoResetRemainingSeconds: number;
  autoResetTotalSeconds: number;
}

interface LiveCheckInViewProps {
  kpis: DashboardKpis;
  scanDisplay: ActiveScanDisplay;
  members: Member[];
  todayIso: string;
  isConnected: boolean;
  toast: { message: string; isError: boolean } | null;
  onSimulateMemberScan: (memberId: number) => void;
  onSimulateUnregisteredScan: () => void;
  onRenewDeniedMember: (member: Member) => void;
  onResetToIdle: () => void;
}

export const LiveCheckInView: React.FC<LiveCheckInViewProps> = ({
  kpis,
  scanDisplay,
  members,
  todayIso,
  isConnected,
  toast,
  onSimulateMemberScan,
  onSimulateUnregisteredScan,
  onRenewDeniedMember,
  onResetToIdle,
}) => {
  const [selectedMemberId, setSelectedMemberId] = useState<string>(
    members[0] ? String(members[0].id) : ''
  );

  const isIdle = scanDisplay.visualState === CheckInVisualState.Idle;
  const isAllowed = scanDisplay.visualState === CheckInVisualState.Allowed;
  const isDenied = scanDisplay.visualState === CheckInVisualState.Denied;
  const hasCountdown =
    !isIdle &&
    scanDisplay.autoResetRemainingSeconds > 0 &&
    scanDisplay.autoResetTotalSeconds > 0;

  const panelClasses = isAllowed
    ? 'bg-[#16A34A] border-[#4ADE80]'
    : isDenied
      ? 'bg-[#DC2626] border-[#FCA5A5]'
      : 'bg-[#1E293B] border-[#334155]';

  const effectiveMemberId =
    selectedMemberId && members.some((m) => String(m.id) === selectedMemberId)
      ? selectedMemberId
      : members[0]
        ? String(members[0].id)
        : '';

  const handleSelectedScan = () => {
    const id = Number(effectiveMemberId);
    if (Number.isFinite(id) && id > 0) {
      onSimulateMemberScan(id);
    }
  };

  return (
    <div className="flex flex-col gap-4 h-full relative">
      {/* TOP KPI CARDS */}
      <div className="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-4 gap-3.5">
        {/* KPI 1: Today Check-Ins */}
        <div
          className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-4 flex items-center justify-between"
          data-testid="kpi-today-checkins"
        >
          <div>
            <p className="text-[13.5px] font-semibold text-[#94A3B8]">دخول اليوم</p>
            <p className="mt-1.5 text-[32px] leading-none font-bold text-[#F59E0B]">
              {kpis.todayCheckInsCount}
            </p>
          </div>
          <div className="w-[46px] h-[46px] rounded-[12px] bg-[#292519] flex items-center justify-center text-[#F59E0B]">
            <Clock className="w-5.5 h-5.5" />
          </div>
        </div>

        {/* KPI 2: Active Members */}
        <div
          className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-4 flex items-center justify-between"
          data-testid="kpi-active-members"
        >
          <div>
            <p className="text-[13.5px] font-semibold text-[#94A3B8]">الاشتراكات الفعالة</p>
            <p className="mt-1.5 text-[32px] leading-none font-bold text-[#22C55E]">
              {kpis.activeMembersCount}
            </p>
          </div>
          <div className="w-[46px] h-[46px] rounded-[12px] bg-[#132A20] flex items-center justify-center text-[#22C55E]">
            <CheckCircle2 className="w-5.5 h-5.5" />
          </div>
        </div>

        {/* KPI 3: Expired Members */}
        <div
          className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-4 flex items-center justify-between"
          data-testid="kpi-expired-members"
        >
          <div>
            <p className="text-[13.5px] font-semibold text-[#94A3B8]">الاشتراكات المنتهية</p>
            <p className="mt-1.5 text-[32px] leading-none font-bold text-[#EF4444]">
              {kpis.expiredMembersCount}
            </p>
          </div>
          <div className="w-[46px] h-[46px] rounded-[12px] bg-[#2D161A] flex items-center justify-center text-[#EF4444]">
            <XCircle className="w-5.5 h-5.5" />
          </div>
        </div>

        {/* KPI 4: Expiring Soon */}
        <div
          className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-4 flex items-center justify-between"
          data-testid="kpi-expiring-soon"
        >
          <div>
            <p className="text-[13.5px] font-semibold text-[#94A3B8]">تنتهي خلال 3 أيام</p>
            <p className="mt-1.5 text-[32px] leading-none font-bold text-[#38BDF8]">
              {kpis.expiringSoonCount}
            </p>
          </div>
          <div className="w-[46px] h-[46px] rounded-[12px] bg-[#142638] flex items-center justify-center text-[#38BDF8]">
            <AlertCircle className="w-5.5 h-5.5" />
          </div>
        </div>
      </div>

      {/* MAIN LIVE STATUS PANEL */}
      <div
        className={`flex-1 min-h-[360px] rounded-[20px] border-2 px-6 py-7 flex flex-col items-center justify-center ${panelClasses}`}
        data-testid="checkin-status-panel"
        data-state={scanDisplay.visualState}
      >
        {/* STATUS ICON BADGE */}
        <div className="mb-3">
          {isIdle && (
            <div className="w-[104px] h-[104px] rounded-full bg-[#0F172A] border-[2.5px] border-[#F59E0B] flex items-center justify-center shadow-lg shadow-amber-500/10">
              <Fingerprint className="w-13 h-13 text-[#F59E0B]" />
            </div>
          )}
          {isAllowed && (
            <div className="w-[82px] h-[82px] rounded-full bg-white flex items-center justify-center shadow-lg">
              <Check className="w-11 h-11 text-[#16A34A] stroke-[3]" />
            </div>
          )}
          {isDenied && (
            <div className="w-[82px] h-[82px] rounded-full bg-white flex items-center justify-center shadow-lg">
              <X className="w-11 h-11 text-[#DC2626] stroke-[3]" />
            </div>
          )}
        </div>

        {/* PRIMARY & SECONDARY HEADLINES */}
        <div className="text-center max-w-3xl mb-3">
          <h2 className="text-2xl md:text-[26px] font-bold text-white leading-snug">
            {scanDisplay.primaryMessage}
          </h2>
          <p className="mt-1.5 text-[15px] text-[#E2E8F0]">
            {scanDisplay.secondaryMessage}
          </p>
        </div>

        {/* SAME-DAY REPEAT CHECK-IN AMBER NOTICE BANNER */}
        {scanDisplay.isRepeatEntryToday && scanDisplay.repeatEntryNotice && (
          <div className="mb-3.5 inline-flex items-center gap-2.5 rounded-full border-2 border-[#F59E0B] bg-[#0F172A]/90 px-5 py-2">
            <span className="flex h-6 w-6 items-center justify-center rounded-full bg-[#F59E0B] text-[#0F172A] font-bold">
              <RotateCcw className="h-3.5 w-3.5" />
            </span>
            <span className="text-[15.5px] font-bold text-[#FDE047]">
              {scanDisplay.repeatEntryNotice}
            </span>
          </div>
        )}

        {/* MEMBER DETAILS CARD (Shown for Allowed or Denied) */}
        {!isIdle && (
          <div className="w-full max-w-[880px] rounded-[14px] border border-white/25 bg-black/25 px-5 py-4 flex flex-col sm:flex-row items-center gap-5">
            <div className="w-[84px] h-[94px] shrink-0 rounded-[10px] border border-white/35 bg-[#0F172A] p-1.5 flex items-center justify-center">
              <FingerprintPreviewGraphic
                active
                status={isAllowed ? 'allowed' : 'denied'}
                label="بصمة"
              />
            </div>

            <div className="grid grid-cols-2 lg:grid-cols-4 gap-4 flex-1 w-full">
              <div>
                <p className="text-xs text-[#E2E8F0]/85">اسم اللاعب</p>
                <p className="mt-1 text-lg font-bold text-white break-words">
                  {scanDisplay.memberName}
                </p>
              </div>
              <div>
                <p className="text-xs text-[#E2E8F0]/85">نوع الاشتراك</p>
                <p className="mt-1 text-[16.5px] font-semibold text-white break-words">
                  {scanDisplay.subscriptionType}
                </p>
              </div>
              <div>
                <p className="text-xs text-[#E2E8F0]/85">تاريخ الانتهاء</p>
                <p className="mt-1 text-lg font-bold text-white text-right whitespace-nowrap" dir="ltr">
                  {scanDisplay.expiryDateDisplay}
                </p>
              </div>
              <div>
                <p className="text-xs text-[#E2E8F0]/85">{scanDisplay.daysMetricLabel}</p>
                <p className="mt-1 text-xl font-bold text-[#FEF08A] whitespace-nowrap">
                  {scanDisplay.daysMetricValue}
                </p>
              </div>
            </div>
          </div>
        )}

        {/* ACTION BUTTONS ON RED / GREEN PANELS */}
        {!isIdle && (
          <div className="mt-4 flex flex-wrap items-center justify-center gap-3">
            {isDenied && scanDisplay.deniedMember && (
              <button
                type="button"
                onClick={() => onRenewDeniedMember(scanDisplay.deniedMember!)}
                className="rounded-xl bg-[#0F172A] px-6 py-2.5 text-base font-bold text-[#FCA5A5] border border-white/30 shadow-md transition hover:bg-[#1E293B] hover:text-white cursor-pointer"
              >
                تجديد الاشتراك الآن
              </button>
            )}
            <button
              type="button"
              onClick={onResetToIdle}
              className="rounded-xl border border-white/50 bg-black/25 px-5 py-2.5 text-sm font-semibold text-white transition hover:bg-black/40 cursor-pointer"
            >
              مسح بصمة جديدة
            </button>
          </div>
        )}

        {/* SUBTLE AUTO-RESET COUNTDOWN INDICATOR */}
        {hasCountdown && (
          <div className="mt-3.5 flex flex-col items-center">
            <p className="text-xs font-semibold text-[#E2E8F0]/90">
              العودة التلقائية خلال {scanDisplay.autoResetRemainingSeconds} ث • جاهز للبصمة التالية فوراً
            </p>
            <div className="mt-1.5 h-1.5 w-64 overflow-hidden rounded-full bg-black/25">
              <div
                className="h-full bg-white/85 transition-all duration-1000 ease-linear"
                style={{
                  width: `${Math.max(
                    0,
                    Math.min(
                      100,
                      (scanDisplay.autoResetRemainingSeconds / scanDisplay.autoResetTotalSeconds) * 100
                    )
                  )}%`,
                }}
              />
            </div>
          </div>
        )}
      </div>

      {/* WEB FINGERPRINT SCANNER SIMULATOR BAR (replaces native Windows ZKTeco USB DLL) */}
      <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4 py-3">
        <div className="flex flex-col xl:flex-row xl:items-center justify-between gap-3">
          <div className="flex items-center gap-2.5 shrink-0">
            <div className="w-8 h-8 rounded-lg bg-[#0F172A] border border-[#334155] flex items-center justify-center text-[#F59E0B] shrink-0">
              <Fingerprint className="w-4.5 h-4.5" />
            </div>
            <div>
              <p className="text-sm font-bold text-[#F8FAFC] whitespace-nowrap">
                محاكي قارئ البصمة (ZKTeco Live10R)
              </p>
              <p className="text-xs text-[#94A3B8]">
                اختبر مسح بصمة لاعب أو تسجيل بصمة جديدة
              </p>
            </div>
          </div>

          <div className="flex flex-wrap xl:flex-nowrap items-center gap-2">
            <label htmlFor="sim-member-select" className="sr-only">
              اختر لاعب لمحاكاة البصمة
            </label>
            <select
              id="sim-member-select"
              value={effectiveMemberId}
              onChange={(e) => setSelectedMemberId(e.target.value)}
              disabled={!isConnected || members.length === 0}
              className="h-10 min-w-[240px] max-w-[320px] rounded-[9px] border border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none disabled:opacity-50"
            >
              {members.map((m) => {
                const valid = isSubscriptionValid(m, todayIso);
                const soon = isExpiringSoon(m, todayIso);
                const tag = !m.isActive
                  ? 'مجمّد'
                  : !valid
                    ? 'منتهي'
                    : soon
                      ? 'ينتهي قريباً'
                      : 'فعال';
                return (
                  <option key={m.id} value={String(m.id)}>
                    {m.fullName} — ({tag}: {getMemberStatusArabic(m, todayIso)})
                  </option>
                );
              })}
            </select>

            <button
              type="button"
              onClick={handleSelectedScan}
              disabled={!isConnected || members.length === 0}
              className="h-10 shrink-0 whitespace-nowrap rounded-[10px] bg-[#F59E0B] px-4 text-sm font-bold text-[#0F172A] transition hover:bg-[#D97706] disabled:opacity-50 cursor-pointer flex items-center gap-1.5"
            >
              <Fingerprint className="w-4 h-4" />
              مسح بصمة اللاعب
            </button>

            <button
              type="button"
              onClick={onSimulateUnregisteredScan}
              disabled={!isConnected}
              className="h-10 shrink-0 whitespace-nowrap rounded-[10px] border border-[#334155] bg-[#273549] px-3.5 text-sm font-semibold text-[#F8FAFC] transition hover:bg-[#334155] disabled:opacity-50 cursor-pointer flex items-center gap-1.5"
            >
              <UserPlus className="w-4 h-4 text-[#F59E0B]" />
              بصمة جديدة (تسجيل لاعب)
            </button>
          </div>
        </div>
      </div>

      {/* FLOATING TOAST NOTIFICATION */}
      {toast && (
        <div
          role="status"
          className={`fixed bottom-6 left-1/2 -translate-x-1/2 z-40 rounded-xl border px-5 py-3 shadow-2xl text-sm font-bold text-white ${
            toast.isError
              ? 'bg-[#DC2626] border-[#FCA5A5]'
              : 'bg-[#16A34A] border-[#86EFAC]'
          }`}
        >
          {toast.message}
        </div>
      )}
    </div>
  );
};
