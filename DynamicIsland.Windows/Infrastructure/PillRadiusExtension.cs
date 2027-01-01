using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using Binding = System.Windows.Data.Binding;

namespace DynamicIsland.Windows.Infrastructure;

/// <summary>Use the rendered button face, including any inset, to keep the ends semicircular.</summary>
public sealed class PillRadiusExtension : MarkupExtension, IMultiValueConverter
{
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var radius = new MultiBinding { Converter = this, Mode = BindingMode.OneWay };
        radius.Bindings.Add(new Binding(nameof(FrameworkElement.ActualWidth)) { RelativeSource = RelativeSource.Self });
        radius.Bindings.Add(new Binding(nameof(FrameworkElement.ActualHeight)) { RelativeSource = RelativeSource.Self });
        return radius.ProvideValue(serviceProvider);
    }

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values is [double width, double height] ? new CornerRadius(Math.Min(width, height) / 2) : default(CornerRadius);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
