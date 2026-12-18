namespace JASIntStoreManagement.Maui.Resources.Styles;

public static class PosColors
{
    public static Color Background => Color.FromArgb("#F8FAFC");
    public static Color Surface => Color.FromArgb("#FFFFFF");
    public static Color SurfaceMuted => Color.FromArgb("#F1F5F9");
    public static Color SurfaceHover => Color.FromArgb("#E2E8F0");
    public static Color Border => Color.FromArgb("#E2E8F0");
    public static Color BorderStrong => Color.FromArgb("#CBD5E1");

    public static Color TextPrimary => Color.FromArgb("#0F172A");
    public static Color TextSecondary => Color.FromArgb("#475569");
    public static Color TextMuted => Color.FromArgb("#94A3B8");

    public static Color Primary => Color.FromArgb("#4F46E5");
    public static Color PrimaryDark => Color.FromArgb("#4338CA");
    public static Color PrimarySoft => Color.FromArgb("#EEF2FF");
    public static Color PrimaryBorder => Color.FromArgb("#C7D2FE");

    public static Color Success => Color.FromArgb("#059669");
    public static Color SuccessSoft => Color.FromArgb("#ECFDF5");
    public static Color SuccessText => Color.FromArgb("#065F46");
    public static Color SuccessBorder => Color.FromArgb("#A7F3D0");

    public static Color Warning => Color.FromArgb("#D97706");
    public static Color WarningSoft => Color.FromArgb("#FFFBEB");
    public static Color WarningText => Color.FromArgb("#92400E");
    public static Color WarningBorder => Color.FromArgb("#FDE68A");

    public static Color Danger => Color.FromArgb("#DC2626");
    public static Color DangerSoft => Color.FromArgb("#FEF2F2");
    public static Color DangerText => Color.FromArgb("#991B1B");
    public static Color DangerBorder => Color.FromArgb("#FECACA");

    public static Color Info => Color.FromArgb("#2563EB");
    public static Color InfoSoft => Color.FromArgb("#EFF6FF");
    public static Color InfoText => Color.FromArgb("#1E40AF");

    public static Color DarkNav => Color.FromArgb("#0F172A");
    public static Color DarkNavActive => Color.FromArgb("#1E293B");
}

public static class PosFormat
{
    public static string Money(decimal amount, string currency = "BDT") =>
        $"{currency} {amount:N2}";

    public static string PaymentMethodLabel(Models.PaymentMethod method) => method switch
    {
        Models.PaymentMethod.Cash => "Cash",
        Models.PaymentMethod.Card => "Card",
        Models.PaymentMethod.MobileWallet => "Mobile Wallet",
        Models.PaymentMethod.BankTransfer => "Bank Transfer",
        Models.PaymentMethod.CashOnDelivery => "Cash on Delivery",
        _ => method.ToString()
    };

    public static string MovementLabel(Models.InventoryMovementType type) => type switch
    {
        Models.InventoryMovementType.Opening => "Opening Stock",
        Models.InventoryMovementType.Purchase => "Received",
        Models.InventoryMovementType.Sale => "Sale",
        Models.InventoryMovementType.Adjustment => "Adjustment",
        Models.InventoryMovementType.PurchaseReturn => "Supplier Return",
        Models.InventoryMovementType.SaleReturn => "Sale Return",
        Models.InventoryMovementType.TransactionReversal => "Reversal",
        Models.InventoryMovementType.TransferOut => "Transfer Out",
        Models.InventoryMovementType.TransferIn => "Transfer In",
        _ => type.ToString()
    };
}

public sealed class PosTheme : Theme
{
    protected override void OnApply()
    {
        PageStyles.Default = _ => _
            .Padding(0)
            .BackgroundColor(PosColors.Background);

        LabelStyles.Default = _ => _
            .TextColor(PosColors.TextPrimary)
            .FontSize(14);

        EntryStyles.Default = _ => _
            .TextColor(PosColors.TextPrimary)
            .PlaceholderColor(PosColors.TextMuted)
            .BackgroundColor(Colors.Transparent)
            .FontSize(14)
            .MinimumHeightRequest(40);

        ButtonStyles.Default = _ => _
            .BackgroundColor(PosColors.Primary)
            .TextColor(Colors.White)
            .FontAttributes(FontAttributes.Bold)
            .FontSize(14)
            .CornerRadius(10)
            .Padding(16, 10)
            .MinimumHeightRequest(42);

        ActivityIndicatorStyles.Default = _ => _
            .Color(PosColors.Primary);
    }
}
