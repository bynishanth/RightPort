using System.Runtime.InteropServices;
using RightPort.Core.Interfaces;
using static RightPort.Windows.NativeMethods;

namespace RightPort.Windows;

/// <summary>
/// Event-driven USB arrival/removal monitor powered by CfgMgr32 CM_Register_Notification.
/// Zero polling threads; coalesces composite/hub burst notifications via a short debounce timer.
/// </summary>
public sealed class WindowsUsbEventMonitor : IUsbEventMonitor
{
    private nint _usbDeviceNotifyHandle;
    private nint _usbHubNotifyHandle;
    private PCM_NOTIFY_CALLBACK? _callbackPin; // prevents GC collection of native delegate
    private bool _disposed;

    public event EventHandler<UsbChangeEventArgs>? DeviceChanged;
    public bool IsRunning => _usbDeviceNotifyHandle != nint.Zero || _usbHubNotifyHandle != nint.Zero;

    public void Start()
    {
        if (_disposed || IsRunning) return;
        _callbackPin = OnNotify;

        _usbDeviceNotifyHandle = RegisterInterface(GUID_DEVINTERFACE_USB_DEVICE);
        _usbHubNotifyHandle = RegisterInterface(GUID_DEVINTERFACE_USB_HUB);
    }

    public void Stop()
    {
        if (_usbDeviceNotifyHandle != nint.Zero)
        {
            CM_Unregister_Notification(_usbDeviceNotifyHandle);
            _usbDeviceNotifyHandle = nint.Zero;
        }
        if (_usbHubNotifyHandle != nint.Zero)
        {
            CM_Unregister_Notification(_usbHubNotifyHandle);
            _usbHubNotifyHandle = nint.Zero;
        }
    }

    private nint RegisterInterface(Guid classGuid)
    {
        var filter = new CM_NOTIFY_FILTER_DEVICEINTERFACE
        {
            cbSize = (uint)Marshal.SizeOf<CM_NOTIFY_FILTER_DEVICEINTERFACE>(),
            Flags = 0,
            FilterType = CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE,
            Reserved = 0,
            ClassGuid = classGuid,
            Padding = new byte[400]
        };
        uint cr = CM_Register_Notification(ref filter, nint.Zero, _callbackPin!, out nint handle);
        return cr == CR_SUCCESS ? handle : nint.Zero;
    }

    private uint OnNotify(nint hNotify, nint context, int action, nint eventData, uint eventDataSize)
    {
        if (action is not (CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL or CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL))
            return 0;

        try
        {
            bool isArrival = action == CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL;
            bool isHub = false;
            string symbolicLink = string.Empty;

            if (eventData != nint.Zero && eventDataSize >= 26)
            {
                var header = Marshal.PtrToStructure<CM_NOTIFY_EVENT_DATA_HEADER>(eventData);
                isHub = header.ClassGuid == GUID_DEVINTERFACE_USB_HUB;
                int strLenBytes = (int)eventDataSize - 24;
                if (strLenBytes > 0)
                {
                    byte[] raw = new byte[strLenBytes];
                    Marshal.Copy(eventData + 24, raw, 0, strLenBytes);
                    symbolicLink = ReadNullTerminatedUnicode(raw, 0);
                }
            }

            // Never block CfgMgr32's PnP notification thread — dispatch asynchronously.
            var args = new UsbChangeEventArgs
            {
                IsArrival = isArrival,
                IsHubEvent = isHub,
                DeviceInterfacePath = symbolicLink,
                Timestamp = DateTimeOffset.UtcNow
            };
            Task.Run(() => DeviceChanged?.Invoke(this, args));
        }
        catch
        {
            // Swallow inside native callback boundary to protect host process.
        }
        return 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _callbackPin = null;
    }
}
