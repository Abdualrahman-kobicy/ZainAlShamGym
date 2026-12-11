import React, { useMemo, useState } from 'react';
import { Info } from 'lucide-react';
import {
  Member,
  SubscriptionPlan,
  SubscriptionPlanOption,
} from '../domain/types';
import {
  addDaysToIsoDate,
  diffDays,
  formatNumber,
  isValidPhoneNumber,
  normalizeDigits,
} from '../domain/gymLogic';

export interface EditMemberPayload {
  id: number;
  fullName: string;
  phoneNumber: string;
  subscriptionType: string;
  subscriptionPrice: number;
  startDate: string;
  expiryDate: string;
  isActive: boolean;
}

interface EditMemberModalProps {
  member: Member | null;
  plans: SubscriptionPlan[];
  todayIso: string;
  onSave: (payload: EditMemberPayload) => void;
  onClose: () => void;
}

export const EditMemberModal: React.FC<EditMemberModalProps> = ({
  member,
  plans,
  todayIso,
  onSave,
  onClose,
}) => {
  const existingDays = member
    ? Math.max(1, diffDays(member.startDate, member.expiryDate))
    : 30;

  const planOptions = useMemo<SubscriptionPlanOption[]>(() => {
    if (!member) return [];
    const list: SubscriptionPlanOption[] = plans
      .filter(
        (p) =>
          p.isActive ||
          p.name.toLowerCase() === member.subscriptionType.toLowerCase()
      )
      .map((p) => ({
        id: p.id,
        name: p.name,
        durationDays: p.durationDays,
        defaultPrice: p.defaultPrice,
        isCustom: false,
      }));

    const matched = list.find(
      (p) => p.name.toLowerCase() === member.subscriptionType.toLowerCase()
    );
    if (!matched && member.subscriptionType.trim()) {
      list.unshift({
        id: 0,
        name: member.subscriptionType,
        durationDays: existingDays,
        defaultPrice: member.subscriptionPrice,
        isCustom: false,
      });
    }

    list.push({
      id: -1,
      name: 'مدة مخصصة (تحديد عدد الأيام)',
      durationDays: existingDays,
      defaultPrice: member.subscriptionPrice,
      isCustom: true,
    });
    return list;
  }, [member, plans, existingDays]);

  const initialMatchedPlan =
    planOptions.find(
      (p) =>
        member && p.name.toLowerCase() === member.subscriptionType.toLowerCase()
    ) ?? planOptions[0];

  const [fullName, setFullName] = useState(member?.fullName ?? '');
  const [phoneNumber, setPhoneNumber] = useState(member?.phoneNumber ?? '');
  const [selectedPlanId, setSelectedPlanId] = useState<number>(
    initialMatchedPlan?.id ?? -1
  );
  const [customDurationDays, setCustomDurationDays] = useState(
    String(existingDays)
  );
  const [priceText, setPriceText] = useState(
    member ? String(member.subscriptionPrice) : '150'
  );
  const [startDate, setStartDate] = useState(member?.startDate ?? todayIso);
  const [expiryDate, setExpiryDate] = useState(member?.expiryDate ?? todayIso);
  const [isActive, setIsActive] = useState(member?.isActive ?? true);
  const [validationError, setValidationError] = useState<string | null>(null);

  if (!member) return null;

  const selectedPlan =
    planOptions.find((p) => p.id === selectedPlanId) ?? planOptions[0];
  const isCustomPlan = selectedPlan?.isCustom ?? false;

  const remainingDiff = diffDays(todayIso, expiryDate);
  const isPreviewValid = isActive && remainingDiff >= 0;
  const remainingPreviewText = !isActive
    ? 'الحساب مجمّد (غير فعال)'
    : remainingDiff >= 0
      ? `متبقي ${remainingDiff} يوم`
      : `منتهي منذ ${Math.abs(remainingDiff)} يوم`;

  const handlePlanChange = (newId: number) => {
    setSelectedPlanId(newId);
    const chosen = planOptions.find((p) => p.id === newId);
    if (!chosen) return;

    if (!chosen.isCustom) {
      setPriceText(String(chosen.defaultPrice));
      setCustomDurationDays(String(chosen.durationDays));
      setStartDate(todayIso);
      setExpiryDate(addDaysToIsoDate(todayIso, chosen.durationDays));
    } else {
      const days = Number.parseInt(normalizeDigits(customDurationDays).trim(), 10);
      if (Number.isInteger(days) && days >= 1 && days <= 3650) {
        setStartDate(todayIso);
        setExpiryDate(addDaysToIsoDate(todayIso, days));
      }
    }
  };

  const handleCustomDaysChange = (val: string) => {
    setCustomDurationDays(val);
    const days = Number.parseInt(normalizeDigits(val).trim(), 10);
    if (Number.isInteger(days) && days >= 1 && days <= 3650) {
      setExpiryDate(addDaysToIsoDate(startDate, days));
    }
  };

  const handleStartDateChange = (newStart: string) => {
    if (!newStart) return;
    setStartDate(newStart);
    if (selectedPlan && !selectedPlan.isCustom) {
      setExpiryDate(addDaysToIsoDate(newStart, selectedPlan.durationDays));
    } else if (isCustomPlan) {
      const days = Number.parseInt(normalizeDigits(customDurationDays).trim(), 10);
      if (Number.isInteger(days) && days >= 1 && days <= 3650) {
        setExpiryDate(addDaysToIsoDate(newStart, days));
      }
    }
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setValidationError(null);

    const trimmedName = fullName.trim();
    if (trimmedName.length < 2) {
      setValidationError('يرجى إدخال الاسم الكامل للاعب (حرفين على الأقل).');
      return;
    }

    const normalizedPhone = normalizeDigits(phoneNumber).trim();
    if (!isValidPhoneNumber(normalizedPhone)) {
      setValidationError(
        'يرجى إدخال رقم جوال صحيح يحتوي على أرقام فقط (7 إلى 15 خانة).'
      );
      return;
    }

    let trimmedType =
      selectedPlan && !selectedPlan.isCustom
        ? selectedPlan.name
        : member.subscriptionType;

    if (isCustomPlan) {
      const days = Number.parseInt(normalizeDigits(customDurationDays).trim(), 10);
      if (!Number.isInteger(days) || days < 1 || days > 3650) {
        setValidationError(
          'يرجى إدخال عدد أيام صحيح للاشتراك المخصص (من 1 إلى 3650 يوم).'
        );
        return;
      }
      trimmedType = `مخصص (${days} يوم)`;
    }

    const parsedPrice = Number.parseFloat(normalizeDigits(priceText).trim());
    if (!Number.isFinite(parsedPrice) || parsedPrice < 0) {
      setValidationError('يرجى إدخال سعر اشتراك صحيح.');
      return;
    }

    if (expiryDate < startDate) {
      setValidationError('تاريخ الانتهاء يجب أن يكون مساوياً أو بعد تاريخ البدء.');
      return;
    }

    onSave({
      id: member.id,
      fullName: trimmedName,
      phoneNumber: normalizedPhone,
      subscriptionType: trimmedType.trim(),
      subscriptionPrice: parsedPrice,
      startDate,
      expiryDate,
      isActive,
    });
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 backdrop-blur-xs p-4 overflow-y-auto"
      role="dialog"
      aria-modal="true"
      aria-labelledby="edit-modal-title"
    >
      <form
        onSubmit={handleSubmit}
        className="w-full max-w-[590px] rounded-2xl border border-[#334155] bg-[#0F172A] p-5 shadow-2xl flex flex-col gap-3.5 my-auto"
      >
        {/* HEADER */}
        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-3">
          <h2 id="edit-modal-title" className="text-xl font-bold text-[#F59E0B]">
            تعديل بيانات اللاعب
          </h2>
          <p className="text-xs text-[#94A3B8] mt-0.5">
            رقم العضوية: #{member.id}
          </p>
        </div>

        {/* FORM */}
        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-4.5 flex flex-col gap-3">
          <div>
            <label
              htmlFor="edit-fullname"
              className="block text-xs text-[#94A3B8] mb-1"
            >
              الاسم الكامل *
            </label>
            <input
              id="edit-fullname"
              type="text"
              value={fullName}
              onChange={(e) => setFullName(e.target.value)}
              className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
            />
          </div>

          <div>
            <label
              htmlFor="edit-phone"
              className="block text-xs text-[#94A3B8] mb-1"
            >
              رقم الجوال *
            </label>
            <input
              id="edit-phone"
              type="text"
              dir="ltr"
              value={phoneNumber}
              onChange={(e) => setPhoneNumber(e.target.value)}
              className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
            />
          </div>

          <div>
            <label
              htmlFor="edit-plan"
              className="block text-xs text-[#94A3B8] mb-1"
            >
              نوع الاشتراك / الباقة *
            </label>
            <select
              id="edit-plan"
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
                htmlFor="edit-custom-days"
                className="block text-xs text-[#94A3B8] mb-1"
              >
                عدد أيام الاشتراك المخصص *
              </label>
              <input
                id="edit-custom-days"
                type="text"
                dir="ltr"
                value={customDurationDays}
                onChange={(e) => handleCustomDaysChange(e.target.value)}
                className="w-full h-9.5 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
              />
            </div>
          )}

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label
                htmlFor="edit-price"
                className="block text-xs text-[#94A3B8] mb-1"
              >
                سعر الاشتراك *
              </label>
              <input
                id="edit-price"
                type="text"
                dir="ltr"
                value={priceText}
                onChange={(e) => setPriceText(e.target.value)}
                className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
              />
            </div>

            <div>
              <label
                htmlFor="edit-start"
                className="block text-xs text-[#94A3B8] mb-1"
              >
                تاريخ البدء *
              </label>
              <input
                id="edit-start"
                type="date"
                dir="ltr"
                value={startDate}
                onChange={(e) => handleStartDateChange(e.target.value)}
                className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-white px-3 text-sm font-bold text-[#0F172A] focus:border-[#F59E0B] focus:outline-none"
              />
            </div>
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label
                htmlFor="edit-expiry"
                className="block text-xs text-[#94A3B8] mb-1"
              >
                تاريخ الانتهاء *
              </label>
              <input
                id="edit-expiry"
                type="date"
                dir="ltr"
                value={expiryDate}
                onChange={(e) => e.target.value && setExpiryDate(e.target.value)}
                className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-white px-3 text-sm font-bold text-[#0F172A] focus:border-[#F59E0B] focus:outline-none"
              />
            </div>

            <div>
              <span className="block text-xs text-[#94A3B8] mb-1">
                الأيام المتبقية (معاينة)
              </span>
              <div
                className={`h-10 rounded-[9px] border-[1.5px] px-3 flex items-center justify-center text-sm font-bold ${
                  isPreviewValid
                    ? 'bg-[#132A20] border-[#22C55E] text-[#4ADE80]'
                    : 'bg-[#2D161A] border-[#EF4444] text-[#FCA5A5]'
                }`}
              >
                {remainingPreviewText}
              </div>
            </div>
          </div>

          {/* Info line */}
          <div className="flex items-center gap-2 text-xs text-[#64748B]">
            <Info className="w-4 h-4 shrink-0" />
            <span>
              تعديل البيانات لا يُسجّل دفعة في السجل المالي — لتحصيل اشتراك جديد استخدم
              &quot;تجديد الاشتراك&quot;
            </span>
          </div>

          <label className="inline-flex items-center gap-2.5 text-sm text-[#F8FAFC] cursor-pointer">
            <input
              type="checkbox"
              checked={isActive}
              onChange={(e) => setIsActive(e.target.checked)}
              className="w-4 h-4 accent-[#F59E0B]"
            />
            <span>حساب اللاعب فعال (غير مجمّد)</span>
          </label>

          {validationError && (
            <div
              role="alert"
              className="rounded-[9px] border border-[#EF4444] bg-[#450A0A] px-3 py-2 text-xs font-semibold text-[#FCA5A5]"
            >
              {validationError}
            </div>
          )}
        </div>

        {/* FOOTER */}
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
            حفظ التعديلات
          </button>
        </div>
      </form>
    </div>
  );
};
