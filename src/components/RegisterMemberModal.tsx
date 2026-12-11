import React, { useMemo, useState } from 'react';
import { Fingerprint } from 'lucide-react';
import {
  PaymentMethod,
  SubscriptionPlan,
  SubscriptionPlanOption,
} from '../domain/types';
import {
  addDaysToIsoDate,
  formatDateTime,
  formatNumber,
  isValidPhoneNumber,
  normalizeDigits,
} from '../domain/gymLogic';
import { audioAlertService } from '../services/audioAlertService';
import { FingerprintPreviewGraphic } from './FingerprintGraphic';

export interface RegisterMemberPayload {
  fullName: string;
  phoneNumber: string;
  fingerprintTemplate: string;
  subscriptionType: string;
  subscriptionPrice: number;
  startDate: string;
  expiryDate: string;
  paymentMethod: PaymentMethod;
  paymentNote: string | null;
}

interface RegisterMemberModalProps {
  open: boolean;
  initialStep: number;
  plans: SubscriptionPlan[];
  todayIso: string;
  onSave: (payload: RegisterMemberPayload) => void;
  onClose: () => void;
}

export const RegisterMemberModal: React.FC<RegisterMemberModalProps> = ({
  open,
  initialStep,
  plans,
  todayIso,
  onSave,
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

  const firstPlan = planOptions[0];
  const [registrationIso] = useState(() => new Date().toISOString());
  const [enrollmentStep, setEnrollmentStep] = useState(initialStep);
  const [fullName, setFullName] = useState('');
  const [phoneNumber, setPhoneNumber] = useState('');
  const [selectedPlanId, setSelectedPlanId] = useState<number>(firstPlan?.id ?? -1);
  const [customDurationDays, setCustomDurationDays] = useState(
    String(firstPlan?.durationDays ?? 30)
  );
  const [priceText, setPriceText] = useState(String(firstPlan?.defaultPrice ?? 150));
  const [paymentMethod, setPaymentMethod] = useState<PaymentMethod>(PaymentMethod.Cash);
  const [paymentNote, setPaymentNote] = useState('');
  const [validationError, setValidationError] = useState<string | null>(null);

  if (!open) return null;

  const selectedPlan =
    planOptions.find((p) => p.id === selectedPlanId) ?? planOptions[0];
  const isCustomPlan = selectedPlan?.isCustom ?? false;
  const isEnrollmentCompleted = enrollmentStep >= 3;

  const parsedDurationDays = isCustomPlan
    ? Number.parseInt(normalizeDigits(customDurationDays).trim(), 10)
    : selectedPlan?.durationDays ?? 30;
  const isValidDuration =
    Number.isInteger(parsedDurationDays) &&
    parsedDurationDays >= 1 &&
    parsedDurationDays <= 3650;

  const expiryDateDisplay = isValidDuration
    ? addDaysToIsoDate(todayIso, parsedDurationDays)
    : '—';

  const enrollmentStatusMessage =
    enrollmentStep === 0
      ? 'ضع الإصبع على الحساس لبدء التسجيل (0/3)...'
      : enrollmentStep === 1
        ? 'تم التقاط اللمسة الأولى (1/3) — اضغط مرة ثانية بنفس الإصبع'
        : enrollmentStep === 2
          ? 'تم التقاط اللمسة الثانية (2/3) — اضغط مرة ثالثة وأخيرة'
          : 'تم تسجيل البصمة بنجاح (3/3) — يمكنك حفظ بيانات اللاعب الآن';

  const handlePlanChange = (newId: number) => {
    setSelectedPlanId(newId);
    const chosen = planOptions.find((p) => p.id === newId);
    if (chosen && !chosen.isCustom) {
      setPriceText(String(chosen.defaultPrice));
      setCustomDurationDays(String(chosen.durationDays));
    }
  };

  const handleTapFingerprint = () => {
    if (enrollmentStep >= 3) return;
    const next = enrollmentStep + 1;
    setEnrollmentStep(next);
    if (next >= 3) {
      audioAlertService.playSuccess();
    } else {
      audioAlertService.playTap();
    }
  };

  const handleRestartEnrollment = () => {
    setEnrollmentStep(0);
    setValidationError(null);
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

    if (!selectedPlan) {
      setValidationError('يرجى اختيار نوع الاشتراك.');
      return;
    }

    if (!isValidDuration) {
      setValidationError('يرجى إدخال عدد أيام صحيح للاشتراك (من 1 إلى 3650 يوم).');
      return;
    }

    const parsedPrice = Number.parseFloat(normalizeDigits(priceText).trim());
    if (!Number.isFinite(parsedPrice) || parsedPrice < 0) {
      setValidationError('يرجى إدخال سعر اشتراك صحيح.');
      return;
    }

    if (!isEnrollmentCompleted) {
      setValidationError('يرجى إكمال مسح البصمة 3 مرات (3/3) قبل حفظ اللاعب.');
      return;
    }

    const subscriptionLabel = selectedPlan.isCustom
      ? `مخصص (${parsedDurationDays} يوم)`
      : selectedPlan.name;

    const noteTrimmed = paymentNote.trim().slice(0, 250);

    audioAlertService.playSuccess();
    onSave({
      fullName: trimmedName,
      phoneNumber: normalizedPhone,
      fingerprintTemplate: `ZKFP_${Date.now()}_${Math.random().toString(36).slice(2, 8).toUpperCase()}`,
      subscriptionType: subscriptionLabel,
      subscriptionPrice: parsedPrice,
      startDate: todayIso,
      expiryDate: addDaysToIsoDate(todayIso, parsedDurationDays),
      paymentMethod,
      paymentNote: noteTrimmed ? noteTrimmed : null,
    });
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 backdrop-blur-xs p-4 overflow-y-auto"
      role="dialog"
      aria-modal="true"
      aria-labelledby="register-modal-title"
    >
      <form
        onSubmit={handleSubmit}
        className="w-full max-w-[820px] rounded-2xl border border-[#334155] bg-[#0F172A] p-5 shadow-2xl flex flex-col gap-3.5 my-auto"
      >
        {/* HEADER */}
        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-3 flex items-center justify-between gap-3">
          <div>
            <h2
              id="register-modal-title"
              className="text-xl font-bold text-[#F59E0B]"
            >
              تسجيل لاعب جديد
            </h2>
            <p className="text-xs text-[#94A3B8] mt-0.5">
              بصمة غير مسجلة — أكمل 3 لمسات على الحساس وأدخل بيانات الاشتراك
            </p>
          </div>
          <div className="rounded-[10px] border border-[#334155] bg-[#0F172A] px-3.5 py-2 text-lg font-bold text-[#F59E0B]">
            {enrollmentStep} / 3
          </div>
        </div>

        {/* BODY */}
        <div className="grid grid-cols-1 md:grid-cols-12 gap-4">
          {/* BIOMETRIC 3-TAP CARD */}
          <div className="md:col-span-4 rounded-[14px] border border-[#334155] bg-[#1E293B] p-4 flex flex-col items-center">
            <h3 className="text-[15px] font-bold text-[#F8FAFC] mb-3">
              تسجيل البصمة (3 لمسات)
            </h3>

            <div
              className={`w-[144px] h-[164px] rounded-[14px] bg-[#0F172A] border-2 p-2 flex items-center justify-center transition-colors ${
                isEnrollmentCompleted ? 'border-[#22C55E]' : 'border-[#334155]'
              }`}
            >
              <FingerprintPreviewGraphic
                active={enrollmentStep > 0}
                status={isEnrollmentCompleted ? 'allowed' : 'enrolling'}
                step={enrollmentStep}
                label="معاينة البصمة"
              />
            </div>

            {/* 3-Tap Stepper Circles */}
            <div className="flex items-center justify-center w-full max-w-[210px] my-4">
              {[1, 2, 3].map((stepNum, idx) => {
                const done = enrollmentStep >= stepNum;
                return (
                  <React.Fragment key={stepNum}>
                    <div
                      className={`w-9 h-9 rounded-full border-2 flex items-center justify-center text-sm font-bold transition-colors ${
                        done
                          ? 'bg-[#16A34A] border-[#4ADE80] text-white'
                          : 'bg-[#0F172A] border-[#475569] text-[#94A3B8]'
                      }`}
                    >
                      {stepNum}
                    </div>
                    {idx < 2 && (
                      <div
                        className={`flex-1 h-[3px] mx-1.5 rounded-full transition-colors ${
                          enrollmentStep >= stepNum + 1 ? 'bg-[#22C55E]' : 'bg-[#334155]'
                        }`}
                      />
                    )}
                  </React.Fragment>
                );
              })}
            </div>

            {/* Status Text */}
            <div className="w-full rounded-[10px] border border-[#334155] bg-[#0F172A] p-2.5 min-h-[54px] flex items-center justify-center text-center">
              <p
                className={`text-xs leading-relaxed ${
                  isEnrollmentCompleted
                    ? 'text-[#4ADE80] font-bold'
                    : 'text-[#94A3B8]'
                }`}
              >
                {enrollmentStatusMessage}
              </p>
            </div>

            <div className="mt-3 flex flex-col gap-2 w-full">
              {!isEnrollmentCompleted && (
                <button
                  type="button"
                  onClick={handleTapFingerprint}
                  className="w-full rounded-[10px] bg-[#F59E0B] py-2 px-3 text-xs font-bold text-[#0F172A] hover:bg-[#D97706] cursor-pointer flex items-center justify-center gap-1.5"
                >
                  <Fingerprint className="w-4 h-4" />
                  لمس الحساس ({enrollmentStep + 1} / 3)
                </button>
              )}
              <button
                type="button"
                onClick={handleRestartEnrollment}
                className="w-full rounded-[10px] border border-[#334155] bg-[#273549] py-2 px-3 text-xs font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
              >
                إعادة مسح البصمة
              </button>
            </div>
          </div>

          {/* MEMBER FORM */}
          <div className="md:col-span-8 rounded-[14px] border border-[#334155] bg-[#1E293B] p-4.5 flex flex-col gap-3">
            <h3 className="text-[15.5px] font-bold text-[#F8FAFC]">
              بيانات اللاعب والاشتراك
            </h3>

            <div>
              <label
                htmlFor="reg-fullname"
                className="block text-xs text-[#94A3B8] mb-1"
              >
                الاسم الكامل *
              </label>
              <input
                id="reg-fullname"
                type="text"
                value={fullName}
                onChange={(e) => setFullName(e.target.value)}
                placeholder="أدخل الاسم الكامل للاعب"
                className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] placeholder-[#64748B] focus:border-[#F59E0B] focus:outline-none"
              />
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <label
                  htmlFor="reg-phone"
                  className="block text-xs text-[#94A3B8] mb-1"
                >
                  رقم الجوال *
                </label>
                <input
                  id="reg-phone"
                  type="text"
                  dir="ltr"
                  value={phoneNumber}
                  onChange={(e) => setPhoneNumber(e.target.value)}
                  placeholder="09xxxxxxxx"
                  className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] placeholder-[#64748B] focus:border-[#F59E0B] focus:outline-none"
                />
              </div>

              <div>
                <label
                  htmlFor="reg-date"
                  className="block text-xs text-[#94A3B8] mb-1"
                >
                  تاريخ التسجيل
                </label>
                <input
                  id="reg-date"
                  type="text"
                  dir="ltr"
                  readOnly
                  value={formatDateTime(registrationIso, false)}
                  className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#162033] px-3 text-sm text-[#94A3B8]"
                />
              </div>
            </div>

            <div>
              <label
                htmlFor="reg-plan"
                className="block text-xs text-[#94A3B8] mb-1"
              >
                نوع الاشتراك *
              </label>
              <select
                id="reg-plan"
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
                  htmlFor="reg-custom-days"
                  className="block text-xs text-[#94A3B8] mb-1"
                >
                  عدد أيام الاشتراك المخصص *
                </label>
                <input
                  id="reg-custom-days"
                  type="text"
                  dir="ltr"
                  value={customDurationDays}
                  onChange={(e) => setCustomDurationDays(e.target.value)}
                  className="w-full h-9.5 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
                />
              </div>
            )}

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <label
                  htmlFor="reg-price"
                  className="block text-xs text-[#94A3B8] mb-1"
                >
                  سعر الاشتراك *
                </label>
                <input
                  id="reg-price"
                  type="text"
                  dir="ltr"
                  value={priceText}
                  onChange={(e) => setPriceText(e.target.value)}
                  className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] focus:border-[#F59E0B] focus:outline-none"
                />
              </div>

              <div>
                <span className="block text-xs text-[#94A3B8] mb-1">
                  تاريخ الانتهاء المحسوب
                </span>
                <div
                  dir="ltr"
                  className="h-10 rounded-[9px] border border-[#22C55E] bg-[#132A20] px-3 flex items-center justify-center text-sm font-bold text-[#4ADE80]"
                >
                  {expiryDateDisplay}
                </div>
              </div>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-12 gap-3">
              <div className="sm:col-span-5">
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

              <div className="sm:col-span-7">
                <label
                  htmlFor="reg-note"
                  className="block text-xs text-[#94A3B8] mb-1"
                >
                  ملاحظة الدفعة
                </label>
                <input
                  id="reg-note"
                  type="text"
                  maxLength={250}
                  value={paymentNote}
                  onChange={(e) => setPaymentNote(e.target.value)}
                  placeholder="اختياري (مثال: رقم التحويل)..."
                  className="w-full h-10 rounded-[9px] border-[1.5px] border-[#334155] bg-[#0F172A] px-3 text-sm text-[#F8FAFC] placeholder-[#64748B] focus:border-[#F59E0B] focus:outline-none"
                />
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
            disabled={!isEnrollmentCompleted}
            className="rounded-[10px] bg-[#16A34A] px-6 py-2.5 text-sm font-bold text-white hover:bg-[#15803D] disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer"
          >
            حفظ وتسجيل اللاعب
          </button>
        </div>
      </form>
    </div>
  );
};
