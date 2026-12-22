using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace TokiCast.WinUI3.Views;

/// <summary>true → 可见，false → 折叠（成员说话指示等小绑定用）。</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
        => value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotImplementedException();
}
