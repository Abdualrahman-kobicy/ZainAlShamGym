using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Domain.Entities;

public sealed class Payment
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public string SubscriptionType { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime PaymentDate { get; set; }
    public DateTime? PreviousExpiryDate { get; set; }
    public DateTime NewExpiryDate { get; set; }
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;
    public string? Note { get; set; }

    public string PaymentMethodDisplay => PaymentMethod.ToArabicDisplay();
    public string NoteDisplay => string.IsNullOrWhiteSpace(Note) ? "—" : Note;
}
