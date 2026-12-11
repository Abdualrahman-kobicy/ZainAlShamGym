namespace ZainAlShamGym.Infrastructure.Biometrics;

public static class ZKTecoSdkConstants
{
    public const int TemplateBufferSize = 2048;
    public const int DefaultImageWidth = 300;
    public const int DefaultImageHeight = 400;

    // ZKFinger SDK 5.3+ standard return/error codes
    public const int ZKFP_ERR_OK = 0;
    public const int ZKFP_ERR_INITLIB = -1;
    public const int ZKFP_ERR_INIT = -2;
    public const int ZKFP_ERR_NO_DEVICE = -3;
    public const int ZKFP_ERR_NOT_SUPPORT = -4;
    public const int ZKFP_ERR_INVALID_PARAM = -5;
    public const int ZKFP_ERR_OPEN = -6;
    public const int ZKFP_ERR_INVALID_HANDLE = -7;
    public const int ZKFP_ERR_CAPTURE = -8;
    public const int ZKFP_ERR_EXTRACT_FP = -9;
    public const int ZKFP_ERR_ABSORT = -10;
    public const int ZKFP_ERR_MEMORY_NOT_ENOUGH = -11;
    public const int ZKFP_ERR_BUSY = -12;
    public const int ZKFP_ERR_ADD_FINGER = -13;
    public const int ZKFP_ERR_DEL_FINGER = -14;
    public const int ZKFP_ERR_FAIL = -17;
    public const int ZKFP_ERR_CANCEL = -18;
    public const int ZKFP_ERR_VERIFY_FP = -20;
    public const int ZKFP_ERR_MERGE = -22;
    public const int ZKFP_ERR_NOT_OPENED = -23;
    public const int ZKFP_ERR_NOT_INIT = -24;
    public const int ZKFP_ERR_ALREADY_OPENED = -25;

    // Device parameter codes
    public const int ParamImageWidth = 1;
    public const int ParamImageHeight = 2;
    public const int ParamImageSize = 106;
    public const int ParamGreenLed = 101;
    public const int ParamRedLed = 102;
    public const int ParamBeep = 104;

    public static bool IsDeviceDisconnectedError(int errorCode) =>
        errorCode is ZKFP_ERR_INVALID_HANDLE
            or ZKFP_ERR_NOT_OPENED
            or ZKFP_ERR_NO_DEVICE
            or ZKFP_ERR_NOT_INIT
            or ZKFP_ERR_OPEN;

    public static string DescribeError(int errorCode) => errorCode switch
    {
        ZKFP_ERR_OK => "تمت العملية بنجاح",
        ZKFP_ERR_INITLIB => "فشل تحميل مكتبة ZKFinger الأصلية (libzkfp.dll)",
        ZKFP_ERR_INIT => "فشل تهيئة نظام البصمة (تأكد من تثبيت تعريف Live10R)",
        ZKFP_ERR_NO_DEVICE => "لم يتم العثور على جهاز بصمة ZKTeco Live10R متصل عبر USB",
        ZKFP_ERR_NOT_SUPPORT => "العملية غير مدعومة من هذا الجهاز",
        ZKFP_ERR_INVALID_PARAM => "معاملات غير صالحة ممررة للجهاز",
        ZKFP_ERR_OPEN => "فشل فتح الاتصال بجهاز البصمة (قد يكون مستخدماً من برنامج آخر)",
        ZKFP_ERR_INVALID_HANDLE => "مقبض الجهاز غير صالح أو تم فصل الجهاز",
        ZKFP_ERR_CAPTURE => "لم يتم التقاط بصمة (لا يوجد إصبع على الحساس)",
        ZKFP_ERR_EXTRACT_FP => "تعذر استخراج سمات البصمة — أعد وضع الإصبع بوضوح",
        ZKFP_ERR_ABSORT => "تم إيقاف عملية القراءة",
        ZKFP_ERR_MEMORY_NOT_ENOUGH => "الذاكرة غير كافية",
        ZKFP_ERR_BUSY => "جهاز البصمة مشغول حالياً",
        ZKFP_ERR_ADD_FINGER => "فشل إضافة البصمة إلى الذاكرة",
        ZKFP_ERR_DEL_FINGER => "فشل حذف البصمة من الذاكرة",
        ZKFP_ERR_FAIL => "فشلت العملية",
        ZKFP_ERR_CANCEL => "تم إلغاء العملية",
        ZKFP_ERR_VERIFY_FP => "البصمة غير مطابقة",
        ZKFP_ERR_MERGE => "فشل دمج البصمات الثلاث — تأكد من استخدام نفس الإصبع",
        ZKFP_ERR_NOT_OPENED => "جهاز البصمة غير مفتوح",
        ZKFP_ERR_NOT_INIT => "مكتبة البصمة غير مهيأة",
        ZKFP_ERR_ALREADY_OPENED => "جهاز البصمة مفتوح مسبقاً",
        _ => $"خطأ غير متوقع من جهاز البصمة (رمز الخطأ: {errorCode})"
    };
}
