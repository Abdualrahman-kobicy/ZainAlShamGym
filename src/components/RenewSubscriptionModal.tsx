import React, { useMemo, useState } from 'react';
import {
  Member,
  PaymentMethod,
  SubscriptionPlan,
  SubscriptionPlanOption,
} from '../domain/types';
import {
  computeRenewalDates,
  formatNumber,
  getMemberStatusArabic,
  normalizeDigits,
} from '../domain/gymLogic';
import { audioAlertService } from '../services/audioAlertService';

export interface RenewSubscriptionPayload {
  memberId: number;
  subscriptionType: string;
  amount: number;
  newStartDate: string;
  newExpiryDate: string;
  paymentMethod: PaymentMethod;
  paymentNote: string | null;
}

interface RenewSubscriptionModalProps {
  member: Member | null;
  plans: SubscriptionPlan[];
  todayIso: string;
  onConfirm: (payload: RenewSubscriptionPayload) => void;
  onClose: () => void;
}

export const RenewSubscriptionModal: React.FC<RenewSubscriptionModalProps> = ({
  member,
  plans,
  todayIso,
  onConfirm,
  onClose,
}) => {
  const planOptions = useMemo<SubscriptionPlanOption[]>(() => {
    const active = plans
      .filter((p) => p.isActive)
      .map((p) => ({
        id: p.id,
        name: p.name,
        durationDays: p.durationDays,
        defaultPrice: p.defaultPrice,
        isCustom: false,
      }));
    active.push({
      id: -1,
      name: 'مدة مخصصة (تحديد عدد الأيام)',
      durationDays: 30,
      defaultPrice: 0,
      isCustom: true,
    });
    return active;
  }, [plans]);

  const initialPlan =
    planOptions.find(
      (p) => !p.isCustom && member && p.name === member.subscriptionType
    ) ?? planOptions[0];

  const [selectedPlanId, setSelectedPlanId] = useState<number>(
    initialPlan?.id ?? -1
  );
  const [customDurationDays, setCustomDurationDays] = useState(
    String(initialPlan?.durationDays ?? 30)
  );
  const [amountText, setAmountText] = useState(
    String(initialPlan?.defaultPrice ?? 150)
  );
  const [paymentMethod, setPaymentMethod] = useState<PaymentMethod>(
    PaymentMethod.Cash
  );
  const [paymentNote, setPaymentNote] = useState('');
  const [validationError, setValidationError] = useState<string | null>(null);

  if (!member) return null;

  const selectedPlan =
    planOptions.find((p) => p.id === selectedPlanId) ?? planOptions[0];
  const isCustomPlan = selectedPlan?.isCustom ?? false;

  const parsedDurationDays = isCustomPlan
    ? Number.parseInt(normalizeDigits(customDurationDays).trim(), 10)
    : selectedPlan?.durationDays ?? 30;
  const isValidDuration =
    Number.isInteger(parsedDurationDays) &&
    parsedDurationDays >= 1 &&
    parsedDurationDays <= 3650;

  const computedDates = isValidDuration
    ? computeRenewalDates(member, parsedDurationDays, todayIso)
    : null;

  const handlePlanChange = (newId: number) => {
    setSelectedPlanId(newId);
    const chosen = planOptions.find((p) => p.id === newId);
    if (chosen && !chosen.isCustom) {
      setAmountText(String(chosen.defaultPrice));
      setCustomDurationDays(String(chosen.durationDays));
    }
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setValidationError(null);

    if (!selectedPlan) {
      setValidationError('يرجى اختيار خطة التجديد.');
      return;
    }

    if (!isValidDuration || !computedDates) {
      setValidationError('يرجى إدخال عدد أيام صحيح (من 1 إلى 3650 يوم).');
      return;
    }

    const amount = Number.parseFloat(normalizeDigits(amountText).trim());
    if (!Number.isFinite(amount) || amount < 0) {
      setValidationError('يرجى إدخال قيمة مبلغ صحيحة.');
      return;
    }

    const subscriptionLabel = selectedPlan.isCustom
      ? `مخصص (${parsedDurationDays} يوم)`
      : selectedPlan.name;

    const noteTrimmed = paymentNote.trim().slice(0, 250);

    audioAlertService.playSuccess();
    onConfirm({
      memberId: member.id,
      subscriptionType: subscriptionLabel,
      amount,
      newStartDate: computedDates.newStartDate,
      newExpiryDate: computedDates.newExpiryDate,
      paymentMethod,
      paymentNote: noteTrimmed ? noteTrimmed : null,
    });
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 backdrop-blur-xs p-4 overflow-y-auto"
      role="dialog"
      aria-modal="true"
      aria-labelledby="renew-modal-title"
    >
      <form
        onSubmit={handleSubmit}
        className="w-full max-w-[540px] rounded-2xl border border-[#334155] bg-[#0F172A] p-5 shadow-2xl flex flex-col gap-3.5 my-auto"
      >
        {/* HEADER SUMMARY */}
        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-3">
          <h2 id="renew-modal-title" className="text-xl font-bold text-[#F59E0B]">
            تجديد اشتراك اللاعب
          </h2>
          <div className="mt-2 flex items-start justify-between gap-3">
            <div>
              <p className="text-[15.5px] font-bold text-[#F8FAFC]">
                {member.fullName}
              </p>
              <p className="text-xs text-[#94A3B8]" dir="ltr">
                {member.phoneNumber}
              </p>
            </div>
            <div className="text-left">
              <p className="text-xs text-[#94A3B8]">
                الانتهاء السابق: <span dir="ltr">{member.expiryDate}</span>
              </p>
              <p className="text-xs font-bold text-[#FCA5A5] mt-0.5">
                {getMemberStatusArabic(member, todayIso)}
              </p>
            </div>
          </div>
        </div>

        {/* RENEWAL FORM */}
        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-4.5 flex flex-col gap-3">
          <div>
            <label
              htmlFor="renew-plan"
              className="block text-xs text-[#94A3B8] mb-1"
            >
              اختر باقة التجديد *
            </label>
            <select
              id="renew-plan"
              value={selectedPlan?.id ?? -1}
              onChange={(e) => handlePlanChange(Number(e.target.value))}
              className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
            >
              {planOptions.map((opt) => (
                <option key={opt.id} value={opt.id}>
                  {opt.isCustom
                    ? opt.name
                    : `${opt.name} — ${formatNumber(opt.defaultPrice)} ل.س`}
                </option>
              ))}
            </select>
          </div>

          {isCustomPlan && (
            <div>
              <label
                htmlFor="renew-custom-days"
                className="block text-xs text-[#94A3B8] mb-1"
              >
                عدد أيام التجديد المخصص *
              </label>
              <input
                id="renew-custom-days"
                type="text"
                dir="ltr"
                value={customDurationDays}
                onChange={(e) => setCustomDurationDays(e.target.value)}
                className="w-full h-9.5 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
              />
            </div>
          )}

          <div className="grid grid-cols-1 sm:grid-cols-12 gap-3">
            <div className="sm:col-span-6">
              <label
                htmlFor="renew-amount"
                className="block text-xs text-[#94A3B8] mb-1"
              >
                المبلغ المدفوع *
              </label>
              <input
                id="renew-amount"
                type="text"
                dir="ltr"
                value={amountText}
                onChange={(e) => setAmountText(e.target.value)}
                className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
              />
            </div>

            <div className="sm:col-span-6">
              <span className="block text-xs text-[#94A3B8] mb-1">
                طريقة الدفع:
              </span>
              <div className="grid grid-cols-2 gap-2 h-10">
                <button
                  type="button"
                  aria-pressed={paymentMethod === PaymentMethod.Cash}
                  onClick={() => setPaymentMethod(PaymentMethod.Cash)}
                  className={`rounded-lg border-[1.5px] text-xs transition cursor-pointer ${
                    paymentMethod === PaymentMethod.Cash
                      ? 'border-[#F59E0B] bg-[#F59E0B] text-[#0F172A] font-bold'
                      : 'border-[#334155] bg-[#0F172A] text-[#94A3B8] font-semibold hover:border-[#F59E0B]'
                  }`}
                >
                  نقدي
                </button>
                <button
                  type="button"
                  aria-pressed={paymentMethod === PaymentMethod.Electronic}
                  onClick={() => setPaymentMethod(PaymentMethod.Electronic)}
                  className={`rounded-lg border-[1.5px] text-xs transition cursor-pointer ${
                    paymentMethod === PaymentMethod.Electronic
                      ? 'border-[#F59E0B] bg-[#F59E0B] text-[#0F172A] font-bold'
                      : 'border-[#334155] bg-[#0F172A] text-[#94A3B8] font-semibold hover:border-[#F59E0B]'
                  }`}
                >
                  إلكتروني
                </button>
              </div>
            </div>
          </div>

          <div>
            <label
              htmlFor="renew-note"
              className="block text-xs text-[#94A3B8] mb-1"
            >
              ملاحظة الدفعة
            </label>
            <input
              id="renew-note"
              type="text"
              maxLength={250}
              value={paymentNote}
              onChange={(e) => setPaymentNote(e.target.value)}
              placeholder="ملاحظة الدفعة (اختياري)..."
              className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] placeholder-[#64748B] focus:border-[#F59E0B] focus:outline-none"
            />
          </div>

          <div className="grid grid-cols-2 gap-3 pt-1">
            <div className="rounded-[10px] border border-[#334155] bg-[#0F172A] px-3 py-2.5">
              <p className="text-xs text-[#94A3B8]">بداية الفترة</p>
              <p className="mt-1 text-sm font-bold text-[#F8FAFC]" dir="ltr">
                {computedDates?.newStartDate ?? '—'}
              </p>
            </div>

            <div className="rounded-[10px] border border-[#22C55E] bg-[#132A20] px-3 py-2.5">
              <p className="text-xs text-[#86EFAC]">تاريخ الانتهاء الجديد</p>
              <p className="mt-1 text-sm font-bold text-[#4ADE80]" dir="ltr">
                {computedDates?.newExpiryDate ?? '—'}
              </p>
            </div>
          </div>

          {validationError && (
            <div
              role="alert"
              className="rounded-[9px] border border-[#EF4444] bg-[#450A0A] px-3 py-2 text-xs font-semibold text-[#FCA5A5]"
            >
              {validationError}
            </div>
          )}
        </div>

        {/* FOOTER ACTIONS */}
        <div className="flex items-center justify-end gap-3 pt-1">
          <button
            type="button"
            onClick={onClose}
            className="rounded-[10px] border border-[#334155] bg-[#273549] px-5 py-2.5 text-sm font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
          >
            إلغاء
          </button>
          <button
            type="submit"
            className="rounded-[10px] bg-[#16A34A] px-6 py-2.5 text-sm font-bold text-white hover:bg-[#15803D] cursor-pointer"
          >
            تأكيد التجديد وحفظ الدفعة
          </button>
        </div>
      </form>
    </div>
  );
};
