using RightPort.Core.Models;

namespace RightPort.Core.Services;

public static class UsbSpeedClassifier
{
    /// <summary>
    /// Determines the negotiated speed strictly from hub IOCTL runtime fields (EX / EX_V2).
    /// NEVER infers negotiated speed from bcdUSB descriptor version or Type-C connector shape.
    /// </summary>
    public static (UsbSpeedCategory Speed, int? VerifiedSignalingMbps) ClassifyNegotiatedSpeed(
        bool exAvailable,
        byte exSpeedByte,
        bool exV2Available,
        bool operatingSuperSpeedOrHigher,
        bool operatingSuperSpeedPlusOrHigher,
        int? bosAdvertisedMaxGbps)
    {
        if (exV2Available && operatingSuperSpeedPlusOrHigher)
        {
            // Only report 20 Gbps if BOS explicitly advertises 20 Gbps; Windows EX_V2 alone
            // confirms SuperSpeedPlus (>= 10 Gbps) but does not distinguish Gen 2x1 vs Gen 2x2.
            int? mbps = bosAdvertisedMaxGbps == 20 ? 20000 : 10000;
            return (UsbSpeedCategory.SuperSpeedPlus, mbps);
        }

        if (exV2Available && operatingSuperSpeedOrHigher)
            return (UsbSpeedCategory.SuperSpeed, 5000);

        if (!exAvailable)
            return (UsbSpeedCategory.Unknown, null);

        return exSpeedByte switch
        {
            0 => (UsbSpeedCategory.LowSpeed, 1),     // 1.5 Mbps (integer rounded; display uses FormatSignaling)
            1 => (UsbSpeedCategory.FullSpeed, 12),
            2 => (UsbSpeedCategory.HighSpeed, 480),
            3 => (UsbSpeedCategory.SuperSpeed, 5000),
            _ => (UsbSpeedCategory.Unknown, null)
        };
    }

    /// <summary>
    /// Determines device-reported capability using EX_V2 flags, BOS capability descriptors,
    /// and bcdUSB strictly as a capability indicator (never as negotiated speed).
    /// </summary>
    public static UsbSpeedCategory ClassifyDeviceCapability(
        bool exV2Available,
        bool capableSuperSpeedOrHigher,
        bool capableSuperSpeedPlusOrHigher,
        ushort bcdUsb,
        int? bosAdvertisedMaxGbps,
        UsbSpeedCategory negotiatedSpeed)
    {
        var cap = UsbSpeedCategory.Unknown;

        if (exV2Available && capableSuperSpeedPlusOrHigher)
            cap = UsbSpeedCategory.SuperSpeedPlus;
        else if (bosAdvertisedMaxGbps >= 10)
            cap = UsbSpeedCategory.SuperSpeedPlus;
        else if (exV2Available && capableSuperSpeedOrHigher)
            cap = UsbSpeedCategory.SuperSpeed;
        else if (bcdUsb >= 0x0310)
            cap = UsbSpeedCategory.SuperSpeedPlus;
        else if (bcdUsb >= 0x0300)
            cap = UsbSpeedCategory.SuperSpeed;
        else if (bcdUsb >= 0x0200)
            cap = UsbSpeedCategory.HighSpeed;
        else if (bcdUsb >= 0x0110)
            cap = UsbSpeedCategory.FullSpeed;
        else if (bcdUsb > 0)
            cap = UsbSpeedCategory.LowSpeed;

        // A device cannot have a lower capability than its verified negotiated speed.
        if (negotiatedSpeed > cap && negotiatedSpeed != UsbSpeedCategory.Usb4OrThunderbolt)
            cap = negotiatedSpeed;

        return cap;
    }

    public static string ToDisplayName(UsbSpeedCategory speed) => speed switch
    {
        UsbSpeedCategory.LowSpeed => "USB 1.0 (Low Speed)",
        UsbSpeedCategory.FullSpeed => "USB 1.1 (Full Speed)",
        UsbSpeedCategory.HighSpeed => "USB 2.0 (High Speed)",
        UsbSpeedCategory.SuperSpeed => "USB 3.x (SuperSpeed)",
        UsbSpeedCategory.SuperSpeedPlus => "USB 3.2 (SuperSpeedPlus)",
        UsbSpeedCategory.Usb4OrThunderbolt => "USB4 / Thunderbolt",
        _ => "Unknown"
    };

    public static string ToShortName(UsbSpeedCategory speed) => speed switch
    {
        UsbSpeedCategory.LowSpeed => "USB 1.0",
        UsbSpeedCategory.FullSpeed => "USB 1.1",
        UsbSpeedCategory.HighSpeed => "USB 2.0",
        UsbSpeedCategory.SuperSpeed => "SuperSpeed",
        UsbSpeedCategory.SuperSpeedPlus => "SuperSpeedPlus",
        UsbSpeedCategory.Usb4OrThunderbolt => "USB4 / TB",
        _ => "Unknown"
    };

    public static string FormatVerifiedSignaling(UsbSpeedCategory speed, int? verifiedMbps, int? bosMaxGbps = null)
    {
        if (speed == UsbSpeedCategory.Unknown) return "Unknown";
        if (speed == UsbSpeedCategory.LowSpeed) return "1.5 Mbps signaling";
        if (speed == UsbSpeedCategory.FullSpeed) return "12 Mbps signaling";
        if (speed == UsbSpeedCategory.HighSpeed) return "480 Mbps signaling";
        if (speed == UsbSpeedCategory.SuperSpeed) return "5 Gbps signaling";
        if (speed == UsbSpeedCategory.SuperSpeedPlus)
        {
            if (bosMaxGbps >= 20 && verifiedMbps >= 20000) return "Up to 20 Gbps (Gen 2x2)";
            return "10 Gbps+ signaling (SuperSpeedPlus)";
        }
        return "USB4 / Thunderbolt link";
    }

    /// <summary>
    /// Rough real-world throughput cap for *fallback reference only* (clearly labeled as unmeasured!).
    /// Never presented as verified bandwidth or used instead of measured data.
    /// </summary>
    public static double? GetReferencePracticalMBps(UsbSpeedCategory speed, UsbDeviceCategory category)
    {
        if (speed == UsbSpeedCategory.Unknown) return null;
        double linkCap = speed switch
        {
            UsbSpeedCategory.LowSpeed => 0.12,
            UsbSpeedCategory.FullSpeed => 1.0,
            UsbSpeedCategory.HighSpeed => 38.0,
            UsbSpeedCategory.SuperSpeed => 420.0,
            UsbSpeedCategory.SuperSpeedPlus => 980.0,
            UsbSpeedCategory.Usb4OrThunderbolt => 2400.0,
            _ => 0.0
        };

        if (category == UsbDeviceCategory.ExternalHdd)
            return Math.Min(linkCap, 130.0); // Mechanical 2.5" HDD practical sequential ceiling

        return linkCap;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) return "Unknown";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int idx = 0;
        while (value >= 1024 && idx < units.Length - 1)
        {
            value /= 1024;
            idx++;
        }
        return idx == 0 ? $"{bytes} B" : $"{value:F1} {units[idx]}";
    }

    public static string FormatDuration(TimeSpan span)
    {
        if (span.TotalSeconds < 1) return "< 1 sec";
        if (span.TotalSeconds < 60) return $"{Math.Round(span.TotalSeconds)} sec";
        if (span.TotalMinutes < 60)
        {
            int mins = (int)Math.Floor(span.TotalMinutes);
            int secs = span.Seconds;
            return secs > 0 && mins < 10 ? $"{mins} min {secs} sec" : $"{Math.Round(span.TotalMinutes)} min";
        }
        int hours = (int)Math.Floor(span.TotalHours);
        int remMins = span.Minutes;
        return remMins > 0 ? $"{hours} hr {remMins} min" : $"{hours} hr";
    }
}
