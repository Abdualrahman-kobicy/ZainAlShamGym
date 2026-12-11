import React, { useState } from 'react';
import { Fingerprint } from 'lucide-react';
import { Member } from '../domain/types';
import { audioAlertService } from '../services/audioAlertService';
import { FingerprintPreviewGraphic } from './FingerprintGraphic';

interface ReEnrollFingerprintModalProps {
  member: Member | null;
  onSave: (memberId: number, newTemplate: string) => void;
  onClose: () => void;
}

export const ReEnrollFingerprintModal: React.FC<ReEnrollFingerprintModalProps> = ({
  member,
  onSave,
  onClose,
}) => {
  const [step, setStep] = useState(0);

  if (!member) return null;

  const isCompleted = step >= 3;
  const statusMessage =
    step === 0
      ? 'يرجى وضع الإصبع على الحساس (1/3)...'
      : step === 1
        ? 'تم التقاط اللمسة الأولى (1/3) — ضع نفس الإصبع مجدداً'
        : step === 2
          ? 'تم التقاط اللمسة الثانية (2/3) — ضع الإصبع مرة ثالثة وأخيرة'
          : 'تم تسجيل البصمة الجديدة بنجاح (3/3) — اضغط حفظ لتحديث بصمة اللاعب';

  const handleTap = () => {
    if (step >= 3) return;
    const next = step + 1;
    setStep(next);
    if (next >= 3) {
      audioAlertService.playSuccess();
    } else {
      audioAlertService.playTap();
    }
  };

  const handleSave = () => {
    if (!isCompleted) return;
    const newTemplate = `ZKFP_REENROLL_${member.id}_${Date.now()}`;
    audioAlertService.playSuccess();
    onSave(member.id, newTemplate);
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 backdrop-blur-xs p-4"
      role="dialog"
      aria-modal="true"
      aria-labelledby="reenroll-modal-title"
    >
      <div className="w-full max-w-[480px] rounded-2xl border border-[#334155] bg-[#0F172A] p-5 shadow-2xl flex flex-col gap-4">
        {/* HEADER */}
        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] px-4.5 py-3.5 flex items-center justify-between gap-3">
          <div>
            <h2
              id="reenroll-modal-title"
              className="text-lg font-bold text-[#F59E0B]"
            >
              إعادة تسجيل البصمة
            </h2>
            <p className="text-sm font-semibold text-[#F8FAFC] mt-0.5">
              {member.fullName}
            </p>
          </div>
          <div className="rounded-[10px] border border-[#334155] bg-[#0F172A] px-3 py-1.5 text-base font-bold text-[#F59E0B]">
            {step} / 3
          </div>
        </div>

        {/* 3-TAP CAPTURE CARD */}
        <div className="rounded-[14px] border border-[#334155] bg-[#1E293B] p-5 flex flex-col items-center">
          <div
            className={`w-[140px] h-[164px] rounded-[14px] bg-[#0F172A] border-2 p-2 flex items-center justify-center transition-colors ${
              isCompleted ? 'border-[#22C55E]' : 'border-[#334155]'
            }`}
          >
            <FingerprintPreviewGraphic
              active={step > 0}
              status={isCompleted ? 'allowed' : 'enrolling'}
              step={step}
              label="معاينة البصمة"
            />
          </div>

          {/* Stepper Circles */}
          <div className="flex items-center justify-center w-full max-w-[230px] my-4">
            {[1, 2, 3].map((stepNum, idx) => {
              const done = step >= stepNum;
              return (
                <React.Fragment key={stepNum}>
                  <div
                    className={`w-9.5 h-9.5 rounded-full border-2 flex items-center justify-center text-sm font-bold transition-colors ${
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
                        step >= stepNum + 1 ? 'bg-[#22C55E]' : 'bg-[#334155]'
                      }`}
                    />
                  )}
                </React.Fragment>
              );
            })}
          </div>

          <div className="w-full rounded-[10px] border border-[#334155] bg-[#0F172A] p-3 text-center">
            <p
              className={`text-xs leading-relaxed ${
                isCompleted ? 'text-[#4ADE80] font-bold' : 'text-[#94A3B8]'
              }`}
            >
              {statusMessage}
            </p>
          </div>

          <div className="mt-4 flex items-center justify-center gap-2.5">
            {!isCompleted && (
              <button
                type="button"
                onClick={handleTap}
                className="rounded-[10px] bg-[#F59E0B] px-4 py-2 text-xs font-bold text-[#0F172A] hover:bg-[#D97706] cursor-pointer flex items-center gap-1.5"
              >
                <Fingerprint className="w-4 h-4" />
                لمس الحساس ({step + 1} / 3)
              </button>
            )}
            <button
              type="button"
              onClick={() => setStep(0)}
              className="rounded-[10px] border border-[#334155] bg-[#273549] px-4 py-2 text-xs font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
            >
              إعادة المسح
            </button>
          </div>
        </div>

        {/* FOOTER */}
        <div className="flex items-center justify-end gap-3">
          <button
            type="button"
            onClick={onClose}
            className="rounded-[10px] border border-[#334155] bg-[#273549] px-5 py-2.5 text-sm font-semibold text-[#F8FAFC] hover:bg-[#334155] cursor-pointer"
          >
            إلغاء
          </button>
          <button
            type="button"
            disabled={!isCompleted}
            onClick={handleSave}
            className="rounded-[10px] bg-[#16A34A] px-6 py-2.5 text-sm font-bold text-white hover:bg-[#15803D] disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer"
          >
            حفظ البصمة الجديدة
          </button>
        </div>
      </div>
    </div>
  );
};
