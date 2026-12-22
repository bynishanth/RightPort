using RightPort.Core.Models;

namespace RightPort.Core.Services;

/// <summary>
/// Correlates USB 2.0 and USB 3.x logical companion ports that share a single physical connector
/// using union-find over Windows IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES companion references.
/// Never treats companion ports of one physical slot as separate ports.
/// </summary>
public static class CompanionPortCorrelator
{
    public static void Correlate(List<PhysicalPortDescriptor> ports, List<UsbDeviceInfo> devices)
    {
        if (ports.Count == 0 && devices.Count == 0) return;

        var parent = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        string Find(string x)
        {
            if (!parent.TryGetValue(x, out var p))
            {
                parent[x] = x;
                return x;
            }
            if (!string.Equals(p, x, StringComparison.OrdinalIgnoreCase))
                parent[x] = Find(p);
            return parent[x];
        }

        void Union(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return;
            var ra = Find(a);
            var rb = Find(b);
            if (string.Equals(ra, rb, StringComparison.OrdinalIgnoreCase)) return;
            // Deterministic canonical key: lexicographically smallest so the key stays stable across runs.
            if (string.Compare(ra, rb, StringComparison.OrdinalIgnoreCase) <= 0)
                parent[rb] = ra;
            else
                parent[ra] = rb;
        }

        foreach (var p in ports)
        {
            foreach (var lk in p.LogicalPortKeys)
                Find(lk);
            for (int i = 1; i < p.LogicalPortKeys.Count; i++)
                Union(p.LogicalPortKeys[0], p.LogicalPortKeys[i]);
        }

        foreach (var d in devices)
        {
            if (!string.IsNullOrWhiteSpace(d.LogicalPortKey))
                Find(d.LogicalPortKey);
            foreach (var comp in d.CompanionPorts)
            {
                if (!string.IsNullOrWhiteSpace(comp.HubSymbolicLink) && comp.PortNumber > 0)
                    Union(d.LogicalPortKey, comp.NormalizedKey);
            }
        }

        // Assign canonical PhysicalPortKey on every device first.
        foreach (var d in devices)
        {
            d.PhysicalPortKey = !string.IsNullOrWhiteSpace(d.LogicalPortKey)
                ? $"phys_{Find(d.LogicalPortKey)}"
                : d.PhysicalPortKey;
        }

        // Merge PhysicalPortDescriptor entries sharing the same root.
        var grouped = new Dictionary<string, List<PhysicalPortDescriptor>>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in ports)
        {
            string seed = p.LogicalPortKeys.FirstOrDefault() ?? p.PhysicalPortKey;
            string rootKey = $"phys_{Find(seed)}";
            if (!grouped.TryGetValue(rootKey, out var list))
            {
                list = [];
                grouped[rootKey] = list;
            }
            list.Add(p);
        }

        var merged = new List<PhysicalPortDescriptor>(grouped.Count);
        foreach (var (physKey, group) in grouped)
        {
            // Prefer the SuperSpeed / higher-capability companion as primary representative.
            var primary = group
                .OrderByDescending(x => x.HighestCapableSpeed)
                .ThenBy(x => x.PrimaryPortNumber)
                .First();

            var allLogical = group
                .SelectMany(g => g.LogicalPortKeys)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var connected = group.FirstOrDefault(g => !string.IsNullOrEmpty(g.ConnectedDeviceIdentityKey));

            merged.Add(new PhysicalPortDescriptor
            {
                PhysicalPortKey = physKey,
                LogicalPortKeys = allLogical,
                HubSymbolicLink = primary.HubSymbolicLink,
                HubName = primary.HubName,
                ControllerName = primary.ControllerName,
                PrimaryPortNumber = primary.PrimaryPortNumber,
                IsTypeC = group.Any(g => g.IsTypeC),
                IsUserConnectable = group.Any(g => g.IsUserConnectable),
                IsExternalHubPort = group.Any(g => g.IsExternalHubPort),
                IsUsb4OrThunderbolt = group.Any(g => g.IsUsb4OrThunderbolt),
                HighestCapableSpeed = group.Max(g => g.HighestCapableSpeed),
                ConnectedDeviceIdentityKey = connected?.ConnectedDeviceIdentityKey,
                ConnectedDeviceName = connected?.ConnectedDeviceName,
                ConnectedSpeed = connected?.ConnectedSpeed ?? UsbSpeedCategory.Unknown,
                LocationPath = primary.LocationPath
            });
        }

        ports.Clear();
        ports.AddRange(merged.OrderBy(p => p.IsExternalHubPort).ThenBy(p => p.ControllerName).ThenBy(p => p.PrimaryPortNumber));
    }

    public static string MakeLogicalPortKey(string hubSymbolicLink, int portNumber) =>
        $"{UsbCompanionPortRef.NormalizeHubLink(hubSymbolicLink)}:{portNumber}";
}
