using System.Windows;

namespace Setae.App.UI;

internal static class UiMotion
{
    public static bool IsReducedMotion => !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast;
}
