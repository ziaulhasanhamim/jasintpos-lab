using System.Runtime.InteropServices;

namespace JASIntStoreManagement.Maui.Helpers;

public static class CursorHelper
{
#if MACCATALYST
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr IntPtr_objc_msgSend(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void Void_objc_msgSend(IntPtr receiver, IntPtr selector);

    private static readonly IntPtr NsCursorClass = ObjCRuntime.Class.GetHandle("NSCursor");
    private static readonly IntPtr PointingHandSel = ObjCRuntime.Selector.GetHandle("pointingHandCursor");
    private static readonly IntPtr ArrowSel = ObjCRuntime.Selector.GetHandle("arrowCursor");
    private static readonly IntPtr SetSel = ObjCRuntime.Selector.GetHandle("set");
#endif

    public static void SetHand()
    {
#if MACCATALYST
        if (NsCursorClass == IntPtr.Zero) return;
        var cursor = IntPtr_objc_msgSend(NsCursorClass, PointingHandSel);
        if (cursor != IntPtr.Zero)
        {
            Void_objc_msgSend(cursor, SetSel);
        }
#endif
    }

    public static void SetArrow()
    {
#if MACCATALYST
        if (NsCursorClass == IntPtr.Zero) return;
        var cursor = IntPtr_objc_msgSend(NsCursorClass, ArrowSel);
        if (cursor != IntPtr.Zero)
        {
            Void_objc_msgSend(cursor, SetSel);
        }
#endif
    }

#if WINDOWS
    public static void ApplyWindowsHandCursor(object? platformView)
    {
        if (platformView is Microsoft.UI.Xaml.UIElement uiElement)
        {
            var hand = Microsoft.UI.Input.InputSystemCursor.Create(Microsoft.UI.Input.InputSystemCursorShape.Hand);
            typeof(Microsoft.UI.Xaml.UIElement)
                .GetProperty("ProtectedCursor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                ?.SetValue(uiElement, hand);
        }
    }
#endif
}

public static class PointerCursorExtensions
{
    public static T WithHandCursor<T>(this T view) where T : VisualNode, MauiReactor.IView
    {
#if MACCATALYST || WINDOWS
        view.GestureRecognizers ??= [];
        view.GestureRecognizers.Add(
            new MauiReactor.PointerGestureRecognizer()
                .OnPointerEntered((Microsoft.Maui.Controls.PointerEventArgs _) => CursorHelper.SetHand())
                .OnPointerExited((Microsoft.Maui.Controls.PointerEventArgs _) => CursorHelper.SetArrow()));
#endif
        return view;
    }

    public static T OnClickableTap<T>(this T view, Action onTap) where T : VisualNode, MauiReactor.IView
    {
        view.GestureRecognizers ??= [];
        view.GestureRecognizers.Add(
            new MauiReactor.TapGestureRecognizer().OnTapped(() =>
            {
#if MACCATALYST || WINDOWS
                CursorHelper.SetArrow();
#endif
                onTap();
            }));
#if MACCATALYST || WINDOWS
        view.GestureRecognizers.Add(
            new MauiReactor.PointerGestureRecognizer()
                .OnPointerEntered((Microsoft.Maui.Controls.PointerEventArgs _) => CursorHelper.SetHand())
                .OnPointerExited((Microsoft.Maui.Controls.PointerEventArgs _) => CursorHelper.SetArrow()));
#endif
        return view;
    }
}
