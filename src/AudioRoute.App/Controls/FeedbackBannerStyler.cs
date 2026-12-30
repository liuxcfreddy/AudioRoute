using System.Windows;
using System.Windows.Controls;

namespace AudioRoute.App.Controls;

/// <summary>Applies the shared warning/success visual state to a page feedback banner.</summary>
internal static class FeedbackBannerStyler
{
    public static void Show(Border banner, TextBlock text, string message, bool warning)
    {
        text.Text = message;
        banner.SetResourceReference(Border.BackgroundProperty, warning ? "AR.WarningSoft" : "AR.SuccessSoft");
        banner.SetResourceReference(Border.BorderBrushProperty, warning ? "AR.WarningBorder" : "AR.SuccessBorder");
        text.SetResourceReference(TextBlock.ForegroundProperty, warning ? "AR.Warning" : "AR.Success");
        banner.BorderThickness = new Thickness(1);
        banner.Visibility = Visibility.Visible;
    }
}
