namespace ZainAlShamGym.Domain.Entities;

public sealed class Member
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public byte[] FingerprintTemplate { get; set; } = Array.Empty<byte>();
    public DateTime RegistrationDate { get; set; }
    public string SubscriptionType { get; set; } = string.Empty;
    public decimal SubscriptionPrice { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime ExpiryDate { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }

    public bool IsSubscriptionValid => IsActive && DateTime.Today <= ExpiryDate.Date;

    public int RemainingDays => DateTime.Today <= ExpiryDate.Date
        ? (ExpiryDate.Date - DateTime.Today).Days
        : 0;

    public int OverdueDays => DateTime.Today > ExpiryDate.Date
        ? (DateTime.Today - ExpiryDate.Date).Days
        : 0;

    public bool IsExpiringSoon => IsSubscriptionValid && RemainingDays <= 3;

    public string StatusArabic => !IsActive
        ? "مجمّد / غير فعال"
        : IsSubscriptionValid
            ? (IsExpiringSoon ? $"ينتهي خلال {RemainingDays} يوم" : "فعال")
            : $"منتهي منذ {OverdueDays} يوم";
}
