using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Foundation.Collections;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace BKGalMgr.Views.Controls;

public sealed partial class IconTextBlock : UserControl
{
    public string Glyph
    {
        get { return (string)GetValue(GlyphProperty); }
        set { SetValue(GlyphProperty, value); }
    }
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph),
        typeof(string),
        typeof(IconTextBlock),
        new PropertyMetadata(null)
    );

    public string Text
    {
        get { return (string)GetValue(TextProperty); }
        set { SetValue(TextProperty, value); }
    }
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(IconTextBlock),
        new PropertyMetadata(default(string))
    );

    public Thickness TextPadding
    {
        get { return (Thickness)GetValue(TextPaddingProperty); }
        set { SetValue(TextPaddingProperty, value); }
    }
    public static readonly DependencyProperty TextPaddingProperty = DependencyProperty.Register(
        nameof(TextPadding),
        typeof(Thickness),
        typeof(IconTextBlock),
        new PropertyMetadata(default(Thickness))
    );

    public IconTextBlock()
    {
        this.InitializeComponent();
        Loaded += IconTextBlock_Loaded;
        IsEnabledChanged += IconTextBlock_IsEnabledChanged;
    }

    private void IconTextBlock_Loaded(object sender, RoutedEventArgs e)
    {
        if (IsEnabled)
            VisualStateManager.GoToState(this, "Enabled", false);
        else
            VisualStateManager.GoToState(this, "Disabled", false);
    }

    private void IconTextBlock_IsEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsEnabled)
            VisualStateManager.GoToState(this, "Enabled", false);
        else
            VisualStateManager.GoToState(this, "Disabled", false);
    }

    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        VisualStateManager.GoToState(this, "PointerOver", false);
        base.OnPointerEntered(e);
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        VisualStateManager.GoToState(this, "Normal", false);
        base.OnPointerExited(e);
    }

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        VisualStateManager.GoToState(this, "Pressed", false);
        base.OnPointerPressed(e);
    }
}
