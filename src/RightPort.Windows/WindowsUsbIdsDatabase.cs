using RightPort.Core.Interfaces;

namespace RightPort.Windows;

/// <summary>
/// Compact offline table of common publicly assigned USB-IF Vendor IDs so RightPort
/// displays readable manufacturers without any network access.
/// </summary>
public sealed class WindowsUsbIdsDatabase : IVendorLookup
{
    private static readonly Dictionary<ushort, string> Vendors = new()
    {
        [0x03F0] = "HP",
        [0x0403] = "FTDI",
        [0x0424] = "Microchip (SMSC)",
        [0x045E] = "Microsoft",
        [0x046D] = "Logitech",
        [0x0480] = "Toshiba",
        [0x04A9] = "Canon",
        [0x04B4] = "Cypress / Infineon",
        [0x04E8] = "Samsung",
        [0x04F2] = "Chicony",
        [0x054C] = "Sony",
        [0x057E] = "Nintendo",
        [0x058F] = "Alcor Micro",
        [0x05AC] = "Apple",
        [0x05E3] = "Genesys Logic",
        [0x067B] = "Prolific",
        [0x0763] = "M-Audio",
        [0x0781] = "SanDisk",
        [0x090C] = "Silicon Motion",
        [0x0930] = "Toshiba",
        [0x0951] = "Kingston",
        [0x0B05] = "ASUS",
        [0x0B95] = "ASIX Electronics",
        [0x0BC2] = "Seagate",
        [0x0BDA] = "Realtek",
        [0x0C45] = "Sonix / Microdia",
        [0x0CF3] = "Qualcomm Atheros",
        [0x0D8C] = "C-Media",
        [0x0E8D] = "MediaTek",
        [0x1058] = "Western Digital",
        [0x10C4] = "Silicon Labs",
        [0x1235] = "Focusrite",
        [0x13D3] = "IMC Networks",
        [0x152D] = "JMicron",
        [0x1532] = "Razer",
        [0x154B] = "PNY",
        [0x174C] = "ASMedia",
        [0x17EF] = "Lenovo",
        [0x18D1] = "Google",
        [0x1908] = "Generic Bridge",
        [0x1A40] = "Terminus Technology",
        [0x1B1C] = "Corsair",
        [0x1BCF] = "Sunplus Innovation",
        [0x1D6B] = "Linux Foundation",
        [0x2109] = "VIA Labs",
        [0x214B] = "Huasheng Electronics",
        [0x22B8] = "Motorola",
        [0x2357] = "TP-Link",
        [0x25A7] = "Areson",
        [0x2717] = "Xiaomi",
        [0x28DE] = "Valve",
        [0x291A] = "Anker",
        [0x2A7A] = "CASUE / Input Device",
        [0x2C7C] = "Quectel",
        [0x2DC8] = "8BitDo",
        [0x30C9] = "Luxvisions (Integrated Camera)",
        [0x3434] = "Keychron",
        [0x413C] = "Dell",
        [0x8086] = "Intel",
        [0x8087] = "Intel Wireless"
    };

    public string? LookupVendorName(ushort vendorId) =>
        Vendors.TryGetValue(vendorId, out var name) ? name : null;
}
