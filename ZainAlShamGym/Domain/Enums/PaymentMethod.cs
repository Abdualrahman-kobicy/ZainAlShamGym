namespace ZainAlShamGym.Domain.Enums;

public enum PaymentMethod
{
    Cash,
    Electronic
}

public static class PaymentMethodExtensions
{
    public const string CashCode = "Cash";
    public const string ElectronicCode = "Electronic";

    public static string ToDatabaseValue(this PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => CashCode,
        PaymentMethod.Electronic => ElectronicCode,
        _ => CashCode
    };

    public static PaymentMethod FromDatabaseValue(string? value)
    {
        if (string.Equals(value?.Trim(), ElectronicCode, StringComparison.OrdinalIgnoreCase))
        {
            return PaymentMethod.Electronic;
        }

        return PaymentMethod.Cash;
    }

    public static string ToArabicDisplay(this PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "نقدي",
        PaymentMethod.Electronic => "إلكتروني",
        _ => "نقدي"
    };
}
