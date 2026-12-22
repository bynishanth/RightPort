using RightPort.Core.Models;

namespace RightPort.Core.Services;

public static class DeviceClassifier
{
    public static UsbDeviceCategory Classify(
        string name,
        string manufacturer,
        byte deviceClass,
        byte deviceSubClass,
        bool isHub,
        bool hasStorageVolume,
        string? mediaType,
        string? serviceName,
        string? driverDesc)
    {
        if (isHub || deviceClass == 0x09)
            return IsDockName(name, driverDesc) ? UsbDeviceCategory.DockingStation : UsbDeviceCategory.Hub;

        string haystack = $"{name} {manufacturer} {driverDesc} {serviceName}".ToLowerInvariant();

        if (IsDockName(name, driverDesc)) return UsbDeviceCategory.DockingStation;
        if (ContainsAny(haystack, "bluetooth", "bthusb", "wireless bluetooth") ||
            (deviceClass == 0xE0 && deviceSubClass == 0x01)) return UsbDeviceCategory.BluetoothAdapter;
        if (ContainsAny(haystack, "webcam", "camera", "video capture", "uvc", "c920", "c922", "brio") || deviceClass == 0x0E)
            return UsbDeviceCategory.Webcam;
        if (ContainsAny(haystack, "xbox", "dualsense", "dualshock", "gamepad", "joystick", "game controller", "xinput", "pro controller"))
            return UsbDeviceCategory.GameController;
        if (ContainsAny(haystack, "audio interface", "focusrite", "scarlett", "microphone", "headset", "dac", "usb audio", "sound blaster") || deviceClass == 0x01)
            return UsbDeviceCategory.AudioInterface;
        if (ContainsAny(haystack, "ethernet", "lan adapter", "gigabit", "realtek usb gbe", "wi-fi", "wifi", "wireless lan", "network adapter", "asix", "rndis") || deviceClass is 0x02 or 0xE0)
            return UsbDeviceCategory.NetworkAdapter;
        if (ContainsAny(haystack, "card reader", "sd/mmc", "sdxc", "cfexpress", "microsd", "genesys logic"))
            return UsbDeviceCategory.CardReader;
        if (ContainsAny(haystack, "iphone", "ipad", "pixel", "galaxy", "android", "oneplus", "nothing phone", "xiaomi", "mtp", "portable device"))
            return UsbDeviceCategory.Smartphone;

        if (hasStorageVolume || deviceClass == 0x08 || ContainsAny(serviceName ?? "", "usbstor", "uaspstor"))
        {
            if (ContainsAny(haystack, "ssd", "solid state", "nvme", "t7", "t5", "t9", "extreme portable", "x9 pro", "x10 pro", "crucial x"))
                return UsbDeviceCategory.ExternalSsd;
            if (string.Equals(mediaType, "SSD", StringComparison.OrdinalIgnoreCase))
                return UsbDeviceCategory.ExternalSsd;
            if (ContainsAny(haystack, "hdd", "hard drive", "expansion", "my passport", "backup plus", "elements", "canvio", "one touch") ||
                string.Equals(mediaType, "HDD", StringComparison.OrdinalIgnoreCase))
                return UsbDeviceCategory.ExternalHdd;
            if (ContainsAny(haystack, "flash", "thumb", "cruzer", "ultra fit", "pendrive", "data traveler", "datatraveler", "jetflash", "bar plus"))
                return UsbDeviceCategory.FlashDrive;
            return UsbDeviceCategory.FlashDrive;
        }

        if (ContainsAny(haystack, "keyboard", "usb kb", "keychron", "k2 ", "k6 "))
            return UsbDeviceCategory.Keyboard;
        if (ContainsAny(haystack, "mouse", "trackball", "mx master", "viper", "deathadder", "g pro", "pebble"))
            return UsbDeviceCategory.Mouse;

        if (deviceClass == 0x03) // Generic HID
            return UsbDeviceCategory.CompositePeripheral;

        if (deviceClass == 0xEF) // Composite (Miscellaneous IAD)
            return UsbDeviceCategory.CompositePeripheral;

        return UsbDeviceCategory.Other;
    }

    public static bool IsLowBandwidthPeripheral(UsbDeviceCategory category) =>
        category is UsbDeviceCategory.Keyboard
            or UsbDeviceCategory.Mouse
            or UsbDeviceCategory.GameController
            or UsbDeviceCategory.BluetoothAdapter
            or UsbDeviceCategory.CompositePeripheral;

    public static bool IsHighBandwidthBeneficiary(UsbDeviceCategory category) =>
        category is UsbDeviceCategory.ExternalHdd
            or UsbDeviceCategory.ExternalSsd
            or UsbDeviceCategory.FlashDrive
            or UsbDeviceCategory.CardReader
            or UsbDeviceCategory.DockingStation
            or UsbDeviceCategory.NetworkAdapter
            or UsbDeviceCategory.Smartphone;

    public static string ToDisplayName(UsbDeviceCategory category) => category switch
    {
        UsbDeviceCategory.ExternalHdd => "External HDD",
        UsbDeviceCategory.ExternalSsd => "External SSD",
        UsbDeviceCategory.FlashDrive => "USB Flash Drive",
        UsbDeviceCategory.Smartphone => "Smartphone",
        UsbDeviceCategory.Hub => "USB Hub",
        UsbDeviceCategory.DockingStation => "Docking Station",
        UsbDeviceCategory.GameController => "Game Controller",
        UsbDeviceCategory.Keyboard => "Keyboard",
        UsbDeviceCategory.Mouse => "Mouse",
        UsbDeviceCategory.Webcam => "Webcam",
        UsbDeviceCategory.AudioInterface => "Audio Interface",
        UsbDeviceCategory.CardReader => "Card Reader",
        UsbDeviceCategory.NetworkAdapter => "Network Adapter",
        UsbDeviceCategory.BluetoothAdapter => "Bluetooth Adapter",
        UsbDeviceCategory.CompositePeripheral => "USB Peripheral",
        _ => "USB Device"
    };

    private static bool IsDockName(string name, string? driverDesc)
    {
        string s = $"{name} {driverDesc}".ToLowerInvariant();
        return ContainsAny(s, "dock", "docking", "thunderbolt dock", "caldigit", "port replicator");
    }

    private static bool ContainsAny(string haystack, params string[] needles) =>
        needles.Any(n => haystack.Contains(n, StringComparison.OrdinalIgnoreCase));
}
