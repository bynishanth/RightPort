using RightPort.Core.Models;

namespace RightPort.Core.Services;

/// <summary>
/// Decides whether and how to show a PulseBar-style smart notification.
/// Avoids noisy alerts for ordinary USB 2.0 keyboards/mice, respects silent/gaming/pause mode,
/// and deduplicates repeated events for the same device + port + speed.
/// </summary>
public sealed class NotificationPolicyService
{
    private readonly Dictionary<string, DateTimeOffset> _recentAlerts = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan _dedupWindow = TimeSpan.FromSeconds(15);

    public NotificationToastModel? Evaluate(
        UsbDeviceInfo device,
        DiagnosticSummary diagnosis,
        AppSettings settings,
        DateTimeOffset nowUtc)
    {
        if (!settings.NotificationsEnabled || settings.SilentMode || settings.GamingMode || settings.PauseMonitoring)
            return null;

        if (device.IsInternalDevice)
            return null;

        // Avoid pestering users about low-bandwidth HID peripherals on USB 2.0.
        if (DeviceClassifier.IsLowBandwidthPeripheral(device.Category) &&
            diagnosis.OverallSeverity <= NotificationSeverity.Blue)
            return null;

        if (settings.OnlyMeaningfulWarnings && !diagnosis.ShouldAlertUser)
            return null;

        string dedupKey = $"{device.IdentityKey}|{device.PhysicalPortKey}|{device.NegotiatedSpeed}|{diagnosis.OverallSeverity}";
        if (_recentAlerts.TryGetValue(dedupKey, out var last) && (nowUtc - last) < _dedupWindow)
            return null;

        _recentAlerts[dedupKey] = nowUtc;
        PruneOld(nowUtc);

        string categoryLabel = diagnosis.OverallSeverity switch
        {
            NotificationSeverity.Red => "SLOWER CONNECTION DETECTED",
            NotificationSeverity.Amber => "POSSIBLE LIMITATION",
            NotificationSeverity.Green => "OPTIMAL CONNECTION",
            NotificationSeverity.Blue => "USB DEVICE CONNECTED",
            _ => "INSUFFICIENT INFORMATION"
        };

        var facts = new List<(string Label, string Value)>
        {
            ("Connected at", UsbSpeedClassifier.ToShortName(device.NegotiatedSpeed))
        };

        if (device.DeviceMaxCapability != UsbSpeedCategory.Unknown)
            facts.Add(("Device supports", UsbSpeedClassifier.ToShortName(device.DeviceMaxCapability)));

        if (!string.IsNullOrWhiteSpace(diagnosis.RecommendedPortLabel) &&
            diagnosis.OverallSeverity >= NotificationSeverity.Amber)
        {
            facts.Add(("Previous best", diagnosis.RecommendedPortLabel!));
        }
        else if (device.HubDepth > 0)
        {
            facts.Add(("Path", device.ConnectionPathLabel));
        }
        else if (diagnosis.OverallSeverity == NotificationSeverity.Green)
        {
            facts.Add(("Status", "Best observed connection"));
        }

        string message = diagnosis.OverallSeverity switch
        {
            NotificationSeverity.Green when device.BestObservedSpeed == null || device.NegotiatedSpeed >= device.BestObservedSpeed
                => "Your device is connected at its fastest recorded speed.",
            _ => diagnosis.Findings.FirstOrDefault()?.RecommendedAction ?? diagnosis.ShortSummary
        };

        bool showBestPort = diagnosis.OverallSeverity >= NotificationSeverity.Amber &&
                            !string.IsNullOrWhiteSpace(diagnosis.RecommendedPortKey) &&
                            !string.Equals(diagnosis.RecommendedPortKey, device.PhysicalPortKey, StringComparison.OrdinalIgnoreCase);

        return new NotificationToastModel
        {
            DeviceIdentityKey = device.IdentityKey,
            Severity = diagnosis.OverallSeverity,
            CategoryLabel = categoryLabel,
            DeviceName = device.EffectiveName,
            Facts = facts,
            Message = message,
            RecommendedPortKey = showBestPort ? diagnosis.RecommendedPortKey : null,
            ShowBestPortAction = showBestPort,
            ShowDiagnoseAction = true,
            CreatedAt = nowUtc
        };
    }

    public void ClearHistory() => _recentAlerts.Clear();

    private void PruneOld(DateTimeOffset nowUtc)
    {
        var stale = _recentAlerts.Where(kv => (nowUtc - kv.Value) > TimeSpan.FromMinutes(5)).Select(kv => kv.Key).ToList();
        foreach (var k in stale) _recentAlerts.Remove(k);
    }
}
