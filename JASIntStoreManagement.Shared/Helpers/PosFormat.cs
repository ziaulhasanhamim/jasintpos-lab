using JASIntStoreManagement.Shared.Enums;

namespace JASIntStoreManagement.Shared.Helpers;

public static class PosFormat
{
    public static string Money(decimal amount, string currency = "BDT") =>
        $"{currency} {amount:N2}";

    public static string PaymentMethodLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Cash",
        PaymentMethod.Card => "Card",
        PaymentMethod.MobileWallet => "Mobile Wallet",
        PaymentMethod.BankTransfer => "Bank Transfer",
        PaymentMethod.CashOnDelivery => "Cash on Delivery",
        _ => method.ToString()
    };

    public static string MovementLabel(InventoryMovementType type) => type switch
    {
        InventoryMovementType.Opening => "Opening Stock",
        InventoryMovementType.Purchase => "Received",
        InventoryMovementType.Sale => "Sale",
        InventoryMovementType.Adjustment => "Adjustment",
        InventoryMovementType.PurchaseReturn => "Supplier Return",
        InventoryMovementType.SaleReturn => "Sale Return",
        InventoryMovementType.TransactionReversal => "Reversal",
        InventoryMovementType.TransferOut => "Transfer Out",
        InventoryMovementType.TransferIn => "Transfer In",
        _ => type.ToString()
    };
}
