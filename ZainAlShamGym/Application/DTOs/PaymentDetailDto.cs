using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Application.DTOs;

public sealed class PaymentDetailDto
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public string MemberName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string SubscriptionType { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime PaymentDate { get; set; }
    public DateTime? PreviousExpiryDate { get; set; }
    public DateTime NewExpiryDate { get; set; }
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;
    public string? Note { get; set; }

    public string PaymentDateFormatted => PaymentDate.ToString("yyyy-MM-dd HH:mm");
    public string NewExpiryDateFormatted => NewExpiryDate.ToString("yyyy-MM-dd");
    public string PaymentMethodDisplay => PaymentMethod.ToArabicDisplay();
    public string NoteDisplay => string.IsNullOrWhiteSpace(Note) ? "—" : Note;
}
