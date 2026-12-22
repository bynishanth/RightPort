using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using RightPort.App.Controls;
using RightPort.Core.Models;
using RightPort.Core.Services;

namespace RightPort.App.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool b = value is true;
        if (Invert) b = !b;
        return b ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Visibility v && (Invert ? v != Visibility.Visible : v == Visibility.Visible);
}

public sealed class NullOrEmptyToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool hasValue = value is string s ? !string.IsNullOrWhiteSpace(s) : value != null;
        if (Invert) hasValue = !hasValue;
        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class SeverityToBrushConverter : IValueConverter
{
    public bool Dim { get; set; }
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var sev = value is NotificationSeverity s ? s : NotificationSeverity.Grey;
        return Dim ? SeverityBrushHelper.GetDimBrush(sev) : SeverityBrushHelper.GetBrush(sev);
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class SpeedToDisplayConverter : IValueConverter
{
    public bool Short { get; set; }
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var sp = value is UsbSpeedCategory c ? c : UsbSpeedCategory.Unknown;
        return Short ? UsbSpeedClassifier.ToShortName(sp) : UsbSpeedClassifier.ToDisplayName(sp);
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class SpeedToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var sp = value is UsbSpeedCategory c ? c : UsbSpeedCategory.Unknown;
        var sev = sp switch
        {
            UsbSpeedCategory.Usb4OrThunderbolt or UsbSpeedCategory.SuperSpeedPlus or UsbSpeedCategory.SuperSpeed => NotificationSeverity.Green,
            UsbSpeedCategory.HighSpeed => NotificationSeverity.Blue,
            UsbSpeedCategory.FullSpeed or UsbSpeedCategory.LowSpeed => NotificationSeverity.Grey,
            _ => NotificationSeverity.Grey
        };
        return SeverityBrushHelper.GetBrush(sev);
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class CategoryToLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is UsbDeviceCategory cat ? DeviceClassifier.ToDisplayName(cat) : "USB Device";
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class CategoryToIconGlyphConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is UsbDeviceCategory cat ? cat switch
        {
            UsbDeviceCategory.ExternalHdd => "\uEDA2",
            UsbDeviceCategory.ExternalSsd => "\uEDA2",
            UsbDeviceCategory.FlashDrive => "\uECF0",
            UsbDeviceCategory.Smartphone => "\uE8EA",
            UsbDeviceCategory.Hub => "\uE8CE",
            UsbDeviceCategory.DockingStation => "\uE7F8",
            UsbDeviceCategory.GameController => "\uE7FC",
            UsbDeviceCategory.Keyboard => "\uE765",
            UsbDeviceCategory.Mouse => "\uE962",
            UsbDeviceCategory.Webcam => "\uE714",
            UsbDeviceCategory.AudioInterface => "\uE7F5",
            UsbDeviceCategory.CardReader => "\uE8B7",
            UsbDeviceCategory.NetworkAdapter => "\uE839",
            UsbDeviceCategory.BluetoothAdapter => "\uE702",
            _ => "\uE88E"
        } : "\uE88E";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class BytesToReadableConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is long b ? UsbSpeedClassifier.FormatBytes(b) : "Unknown";
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class NotNullToBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value != null;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class EnumEqualsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value != null && parameter != null && string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true && parameter != null ? Enum.Parse(targetType, parameter.ToString()!, true) : Binding.DoNothing;
}
