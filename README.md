# نادي زين الشام الرياضي — نظام إدارة الصالة (Web Edition)

Web application migrated from the original Windows WPF (.NET 8) desktop codebase to **React + TypeScript + Vite + Tailwind CSS**.

## Features Ported
- **شاشة الاستقبال والبصمة (Live Check-In)**: Dashboard KPIs (`دخول اليوم`, `الاشتراكات الفعالة`, `الاشتراكات المنتهية`, `تنتهي خلال 3 أيام`), full-screen Idle / Allowed (Green) / Denied (Red) verification panels, same-day repeat entry notice, auto-reset countdown, 2-click renewal from denied alert, and an interactive **Web Fingerprint Scanner Simulator** (ZKTeco Live10R).
- **إدارة اللاعبين (Members Directory)**: Live search by name or phone number, status filter pills, register new member with 3-tap biometric enrollment stepper, edit member details, renew subscriptions, re-enroll fingerprint, and delete member.
- **السجل المالي وسجل الدخول (Reports & Logs)**: Date range filters (`اليوم`, `هذا الشهر`, `الكل`), 6 financial and attendance summary KPIs (including Cash vs. Electronic split), and tabbed attendance & financial logs.
- **الإعدادات والنسخ الاحتياطي (Settings & Backup)**: Subscription plan CRUD, Web Audio API tone alerts with mute & test buttons, and localStorage persistence with JSON backup snapshots, export, and restore.

## Running Locally
```bash
npm install
npm run dev
```
The dev server runs on `http://0.0.0.0:3000`.
