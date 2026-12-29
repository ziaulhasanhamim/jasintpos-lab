namespace JASIntStoreManagement.Maui.Helpers;

public static class CursorHelper
{
    public static void SetHand()
    {
    }

    public static void SetArrow()
    {
    }
}

public static class PointerCursorExtensions
{
    public static T WithHandCursor<T>(this T view) where T : VisualNode, MauiReactor.IView => view;

    public static T OnClickableTap<T>(this T view, Action onTap) where T : VisualNode, MauiReactor.IView
    {
        view.GestureRecognizers ??= [];
        view.GestureRecognizers.Add(new MauiReactor.TapGestureRecognizer().OnTapped(onTap));
        return view;
    }
}
