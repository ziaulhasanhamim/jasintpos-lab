namespace JASIntStoreManagement.Maui.Helpers;

public enum PosShortcutAction
{
    FocusSearch,
    CustomerPicker,
    HoldBill,
    CompleteSale,
    Escape
}

public static class KeyboardShortcutHelper
{
    public static event Action<PosShortcutAction>? ShortcutTriggered;

    public static void Trigger(PosShortcutAction action) => ShortcutTriggered?.Invoke(action);
}
