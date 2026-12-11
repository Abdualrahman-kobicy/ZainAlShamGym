namespace ZainAlShamGym.Domain.Entities;

public sealed class SubscriptionPlan
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int DurationDays { get; set; }
    public decimal DefaultPrice { get; set; }
    public bool IsActive { get; set; } = true;
}
