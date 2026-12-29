namespace JASIntStoreManagement.Maui.Components;

[Scaffold(typeof(Shiny.Maui.Controls.SkeletonView))]
public partial class ShinySkeletonView
{
    protected override void OnAddChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null)
        {
            NativeControl.Content = view;
            return;
        }
        base.OnAddChild(widget, childControl);
    }

    protected override void OnRemoveChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null && ReferenceEquals(NativeControl.Content, view))
        {
            NativeControl.Content = null;
            return;
        }
        base.OnRemoveChild(widget, childControl);
    }
}

[Scaffold(typeof(Shiny.Maui.Controls.FrostedGlassView))]
public partial class ShinyFrostedGlassView
{
    protected override void OnAddChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null)
        {
            NativeControl.GlassContent = view;
            return;
        }
        base.OnAddChild(widget, childControl);
    }

    protected override void OnRemoveChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null && ReferenceEquals(NativeControl.GlassContent, view))
        {
            NativeControl.GlassContent = null;
            return;
        }
        base.OnRemoveChild(widget, childControl);
    }
}

[Scaffold(typeof(Shiny.Maui.Controls.BadgeView))]
public partial class ShinyBadgeView
{
    protected override void OnAddChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null)
        {
            NativeControl.Content = view;
            return;
        }
        base.OnAddChild(widget, childControl);
    }

    protected override void OnRemoveChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null && ReferenceEquals(NativeControl.Content, view))
        {
            NativeControl.Content = null;
            return;
        }
        base.OnRemoveChild(widget, childControl);
    }
}

[Scaffold(typeof(Shiny.Maui.Controls.PillView))]
public partial class ShinyPillView { }

[Scaffold(typeof(Shiny.Maui.Controls.ShinyButton))]
public partial class ShinyActionButton { }

[Scaffold(typeof(Shiny.Maui.Controls.Collections.CollectionControlBase))]
public partial class CollectionControlBase { }

[Scaffold(typeof(Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid))]
public partial class ShinyVirtualizedGrid { }

[Scaffold(typeof(Shiny.Maui.Controls.Avatar))]
public partial class ShinyAvatar { }

[Scaffold(typeof(Shiny.Maui.Controls.Gauge))]
public partial class ShinyGauge { }

public abstract partial class AnimatedBorder<T>
{
    protected override void OnAddChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null)
        {
            NativeControl.Content = view;
            return;
        }
        base.OnAddChild(widget, childControl);
    }

    protected override void OnRemoveChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null && ReferenceEquals(NativeControl.Content, view))
        {
            NativeControl.Content = null;
            return;
        }
        base.OnRemoveChild(widget, childControl);
    }
}

[Scaffold(typeof(Shiny.Maui.Controls.AnimatedBorder))]
public partial class AnimatedBorder { }

[Scaffold(typeof(Shiny.Maui.Controls.BorderBeam))]
public partial class ShinyBorderBeam { }

[Scaffold(typeof(Shiny.Maui.Controls.ShineBorder))]
public partial class ShinyShineBorder { }

[Scaffold(typeof(Shiny.Maui.Controls.AnimatedBackground))]
public partial class ShinyAnimatedBackground
{
    protected override void OnAddChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null)
        {
            NativeControl.Content = view;
            return;
        }
        base.OnAddChild(widget, childControl);
    }

    protected override void OnRemoveChild(VisualNode widget, BindableObject childControl)
    {
        if (childControl is MauiControls.View view && NativeControl is not null && ReferenceEquals(NativeControl.Content, view))
        {
            NativeControl.Content = null;
            return;
        }
        base.OnRemoveChild(widget, childControl);
    }
}

[Scaffold(typeof(Shiny.Maui.Controls.Expander))]
public partial class ShinyExpander { }

[Scaffold(typeof(Shiny.Maui.Controls.Barcodes.BarcodeView))]
public partial class ShinyBarcodeView { }

[Scaffold(typeof(Shiny.Maui.Controls.ShinyFlexLayout))]
public partial class ShinyFlex { }
