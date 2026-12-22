using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RightPort.Windows;

internal static class NativeMethods
{
    // Device Interface GUIDs (usbiodef.h, ntddstor.h, winioctl.h)
    public static readonly Guid GUID_DEVINTERFACE_USB_HOST_CONTROLLER = new("3ABF6F2D-71C4-462A-8A92-1E6861E6AF27");
    public static readonly Guid GUID_DEVINTERFACE_USB_HUB             = new("F18A0E88-C30C-11D0-8815-00A0C906BED8");
    public static readonly Guid GUID_DEVINTERFACE_USB_DEVICE          = new("A5DCBF10-6530-11D2-901F-00C04FB951ED");
    public static readonly Guid GUID_DEVINTERFACE_DISK                = new("53F56307-B6BF-11D0-94F2-00A0C91EFB8B");
    public static readonly Guid GUID_DEVINTERFACE_VOLUME              = new("53F5630D-B6BF-11D0-94F2-00A0C91EFB8B");

    // USB IOCTLs: CTL_CODE(FILE_DEVICE_USB = 0x22, func, METHOD_BUFFERED = 0, FILE_ANY_ACCESS = 0)
    public const uint IOCTL_USB_GET_ROOT_HUB_NAME                 = 0x00220408; // func 258 (HCD_GET_ROOT_HUB_NAME)
    public const uint IOCTL_USB_GET_NODE_INFORMATION              = 0x00220408; // func 258 (USB_GET_NODE_INFORMATION)
    public const uint IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION = 0x00220410; // func 260
    public const uint IOCTL_USB_GET_NODE_CONNECTION_NAME          = 0x00220414; // func 261
    public const uint IOCTL_USB_GET_NODE_CONNECTION_DRIVERKEY_NAME = 0x00220420; // func 264
    public const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX = 0x00220448; // func 274
    public const uint IOCTL_USB_GET_HUB_CAPABILITIES_EX           = 0x00220450; // func 276
    public const uint IOCTL_USB_GET_HUB_INFORMATION_EX            = 0x00220454; // func 277
    public const uint IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES     = 0x00220458; // func 278
    public const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2 = 0x0022045C; // func 279

    // Storage / Volume IOCTLs
    public const uint IOCTL_STORAGE_GET_DEVICE_NUMBER             = 0x002D1080;
    public const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS        = 0x00560000;

    // SetupAPI flags
    public const uint DIGCF_PRESENT         = 0x00000002;
    public const uint DIGCF_ALLCLASSES      = 0x00000004;
    public const uint DIGCF_DEVICEINTERFACE = 0x00000010;

    // File flags
    public const uint GENERIC_READ            = 0x80000000;
    public const uint GENERIC_WRITE           = 0x40000000;
    public const uint FILE_SHARE_READ         = 0x00000001;
    public const uint FILE_SHARE_WRITE        = 0x00000002;
    public const uint FILE_SHARE_DELETE       = 0x00000004;
    public const uint CREATE_NEW              = 1;
    public const uint OPEN_EXISTING           = 3;
    public const uint FILE_ATTRIBUTE_NORMAL   = 0x00000080;
    public const uint FILE_FLAG_NO_BUFFERING  = 0x20000000;
    public const uint FILE_FLAG_WRITE_THROUGH = 0x80000000;
    public const uint FILE_FLAG_SEQUENTIAL_SCAN = 0x08000000;

    // VirtualAlloc
    public const uint MEM_COMMIT  = 0x1000;
    public const uint MEM_RESERVE = 0x2000;
    public const uint MEM_RELEASE = 0x8000;
    public const uint PAGE_READWRITE = 0x04;

    // Configuration Manager status codes
    public const uint CR_SUCCESS         = 0x00000000;
    public const uint CR_BUFFER_SMALL    = 0x0000001A;
    public const uint CR_NO_SUCH_DEVNODE = 0x0000000D;

    // CM_Register_Notification
    public const int CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE = 0;
    public const int CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL = 0;
    public const int CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL = 1;

    // DEVPROPTYPE
    public const uint DEVPROP_TYPE_BOOLEAN     = 0x00000011;
    public const uint DEVPROP_TYPE_STRING      = 0x00000012;
    public const uint DEVPROP_TYPE_STRING_LIST = 0x00002012;

    // USB descriptors
    public const byte USB_DESCRIPTOR_TYPE_STRING = 0x03;
    public const byte USB_DESCRIPTOR_TYPE_BOS    = 0x0F;
    public const byte USB_CAP_TYPE_SUPERSPEED_PLUS = 0x0A;

    // DEVPKEYs (devpkey.h)
    public static readonly DEVPROPKEY DEVPKEY_Device_DeviceDesc            = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 2);
    public static readonly DEVPROPKEY DEVPKEY_Device_Service               = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 6);
    public static readonly DEVPROPKEY DEVPKEY_Device_Class                 = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 9);
    public static readonly DEVPROPKEY DEVPKEY_Device_Driver                = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 11);
    public static readonly DEVPROPKEY DEVPKEY_Device_Manufacturer          = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 13);
    public static readonly DEVPROPKEY DEVPKEY_Device_FriendlyName          = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
    public static readonly DEVPROPKEY DEVPKEY_Device_LocationInfo          = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 15);
    public static readonly DEVPROPKEY DEVPKEY_Device_CompatibleIds         = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 4);
    public static readonly DEVPROPKEY DEVPKEY_Device_HardwareIds           = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 3);
    public static readonly DEVPROPKEY DEVPKEY_Device_LocationPaths         = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 37);
    public static readonly DEVPROPKEY DEVPKEY_Device_InstanceId            = new(new Guid("78C34FC8-104A-4ACA-9EA4-524D52996E57"), 256);
    public static readonly DEVPROPKEY DEVPKEY_Device_Parent                = new(new Guid("4340A6C5-93FA-4706-972C-7B648008A5A7"), 8);
    public static readonly DEVPROPKEY DEVPKEY_Device_Children              = new(new Guid("4340A6C5-93FA-4706-972C-7B648008A5A7"), 9);
    public static readonly DEVPROPKEY DEVPKEY_Device_SafeRemovalRequired   = new(new Guid("AFD97640-86A3-4210-B67C-289C41AABE55"), 2);
    public static readonly DEVPROPKEY DEVPKEY_Device_BusReportedDeviceDesc = new(new Guid("540B947E-8B40-45BC-A8A2-6A0B894CBDA2"), 4);
    public static readonly DEVPROPKEY DEVPKEY_Device_BiosDeviceName        = new(new Guid("540B947E-8B40-45BC-A8A2-6A0B894CBDA2"), 10);
    public static readonly DEVPROPKEY DEVPKEY_Device_DriverDesc            = new(new Guid("A8B865DD-2E3D-4094-AD97-E593A70C75D6"), 4);

    // USB protocol bitmasks
    public const uint USB_PROTOCOL_110 = 0x01;
    public const uint USB_PROTOCOL_200 = 0x02;
    public const uint USB_PROTOCOL_300 = 0x04;

    // USB_NODE_CONNECTION_INFORMATION_EX_V2_FLAGS bitmasks
    public const uint V2_OPERATING_AT_SS_OR_HIGHER  = 0x01;
    public const uint V2_SS_CAPABLE_OR_HIGHER       = 0x02;
    public const uint V2_OPERATING_AT_SSP_OR_HIGHER = 0x04;
    public const uint V2_SSP_CAPABLE_OR_HIGHER      = 0x08;

    // USB_PORT_PROPERTIES bitmasks
    public const uint PORT_PROP_USER_CONNECTABLE      = 0x01;
    public const uint PORT_PROP_DEBUG_CAPABLE         = 0x02;
    public const uint PORT_PROP_MULTIPLE_COMPANIONS   = 0x04;
    public const uint PORT_PROP_CONNECTOR_IS_TYPE_C   = 0x08;

    [StructLayout(LayoutKind.Sequential)]
    public struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;
        public DEVPROPKEY(Guid fmtid, uint pid) { this.fmtid = fmtid; this.pid = pid; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SP_DEVINFO_DATA
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public nint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SP_DEVICE_INTERFACE_DATA
    {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public nint Reserved;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct USB_DEVICE_DESCRIPTOR
    {
        public byte bLength;
        public byte bDescriptorType;
        public ushort bcdUSB;
        public byte bDeviceClass;
        public byte bDeviceSubClass;
        public byte bDeviceProtocol;
        public byte bMaxPacketSize0;
        public ushort idVendor;
        public ushort idProduct;
        public ushort bcdDevice;
        public byte iManufacturer;
        public byte iProduct;
        public byte iSerialNumber;
        public byte bNumConfigurations;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct USB_ENDPOINT_DESCRIPTOR
    {
        public byte bLength;
        public byte bDescriptorType;
        public byte bEndpointAddress;
        public byte bmAttributes;
        public ushort wMaxPacketSize;
        public byte bInterval;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct USB_PIPE_INFO
    {
        public USB_ENDPOINT_DESCRIPTOR EndpointDescriptor;
        public uint ScheduleOffset;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct USB_NODE_CONNECTION_INFORMATION_EX
    {
        public uint ConnectionIndex;
        public USB_DEVICE_DESCRIPTOR DeviceDescriptor;
        public byte CurrentConfigurationValue;
        public byte Speed;
        public byte DeviceIsHub;
        public ushort DeviceAddress;
        public uint NumberOfOpenPipes;
        public uint ConnectionStatus;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct USB_NODE_CONNECTION_INFORMATION_EX_V2
    {
        public uint ConnectionIndex;
        public uint Length;
        public uint SupportedUsbProtocols;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct STORAGE_DEVICE_NUMBER
    {
        public uint DeviceType;
        public uint DeviceNumber;
        public uint PartitionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DISK_EXTENT
    {
        public uint DiskNumber;
        public long StartingOffset;
        public long ExtentLength;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VOLUME_DISK_EXTENTS
    {
        public uint NumberOfDiskExtents;
        public DISK_EXTENT Extents;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CM_NOTIFY_FILTER_DEVICEINTERFACE
    {
        public uint cbSize;
        public uint Flags;
        public int FilterType;
        public uint Reserved;
        public Guid ClassGuid;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 400)]
        public byte[] Padding;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CM_NOTIFY_EVENT_DATA_HEADER
    {
        public int FilterType;
        public uint Reserved;
        public Guid ClassGuid;
        // SymbolicLink WCHAR[1] starts at offset 24
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    public delegate uint PCM_NOTIFY_CALLBACK(nint hNotify, nint context, int action, nint eventData, uint eventDataSize);

    // Kernel32
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        nint lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        nint hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        byte[]? lpInBuffer,
        uint nInBufferSize,
        byte[]? lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        nint lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern unsafe bool ReadFile(
        SafeFileHandle hFile,
        void* lpBuffer,
        uint nNumberOfBytesToRead,
        out uint lpNumberOfBytesRead,
        nint lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern unsafe bool WriteFile(
        SafeFileHandle hFile,
        void* lpBuffer,
        uint nNumberOfBytesToWrite,
        out uint lpNumberOfBytesWritten,
        nint lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FlushFileBuffers(SafeFileHandle hFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetFilePointerEx(SafeFileHandle hFile, long liDistanceToMove, out long lpNewFilePointer, uint dwMoveMethod);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetFileSizeEx(SafeFileHandle hFile, out long lpFileSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern nint VirtualAlloc(nint lpAddress, nuint dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool VirtualFree(nint lpAddress, nuint dwSize, uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetDiskFreeSpaceW(
        string lpRootPathName,
        out uint lpSectorsPerCluster,
        out uint lpBytesPerSector,
        out uint lpNumberOfFreeClusters,
        out uint lpTotalNumberOfClusters);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetVolumeInformationW(
        string lpRootPathName,
        char[]? lpVolumeNameBuffer,
        uint nVolumeNameSize,
        out uint lpVolumeSerialNumber,
        out uint lpMaximumComponentLength,
        out uint lpFileSystemFlags,
        char[]? lpFileSystemNameBuffer,
        uint nFileSystemNameSize);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetVolumePathNamesForVolumeNameW(
        string lpszVolumeName,
        char[] lpszVolumePathNames,
        uint cchBufferLength,
        out uint lpcchReturnLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern uint GetDriveTypeW(string lpRootPathName);

    // SetupAPI
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern nint SetupDiGetClassDevsW(
        in Guid classGuid,
        string? enumerator,
        nint hwndParent,
        uint flags);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern nint SetupDiGetClassDevsW(
        nint classGuid,
        string? enumerator,
        nint hwndParent,
        uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiDestroyDeviceInfoList(nint deviceInfoSet);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiEnumDeviceInterfaces(
        nint deviceInfoSet,
        nint deviceInfoData,
        in Guid interfaceClassGuid,
        uint memberIndex,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiGetDeviceInterfaceDetailW(
        nint deviceInfoSet,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
        byte[]? deviceInterfaceDetailData,
        uint deviceInterfaceDetailDataSize,
        out uint requiredSize,
        nint deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiGetDeviceInterfaceDetailW(
        nint deviceInfoSet,
        ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
        byte[]? deviceInterfaceDetailData,
        uint deviceInterfaceDetailDataSize,
        out uint requiredSize,
        ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiEnumDeviceInfo(
        nint deviceInfoSet,
        uint memberIndex,
        ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetupDiGetDevicePropertyW(
        nint deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData,
        in DEVPROPKEY propertyKey,
        out uint propertyType,
        byte[]? propertyBuffer,
        uint propertyBufferSize,
        out uint requiredSize,
        uint flags);

    // CfgMgr32
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    public static extern uint CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    public static extern uint CM_Get_Child(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    public static extern uint CM_Get_Sibling(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    public static extern uint CM_Get_Device_IDW(uint dnDevInst, char[] buffer, int bufferLen, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    public static extern uint CM_Get_DevNode_PropertyW(
        uint dnDevInst,
        in DEVPROPKEY propertyKey,
        out uint propertyType,
        byte[]? propertyBuffer,
        ref uint propertyBufferSize,
        uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    public static extern uint CM_Register_Notification(
        ref CM_NOTIFY_FILTER_DEVICEINTERFACE pFilter,
        nint pContext,
        PCM_NOTIFY_CALLBACK pCallback,
        out nint pNotifyContext);

    [DllImport("cfgmgr32.dll")]
    public static extern uint CM_Unregister_Notification(nint notifyContext);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    public static extern uint CM_Request_Device_EjectW(
        uint dnDevInst,
        out int pVetoType,
        char[] pszVetoName,
        int ulNameLength,
        uint ulFlags);

    public static string NormalizeDevicePath(string symbolicLink)
    {
        if (string.IsNullOrWhiteSpace(symbolicLink)) return string.Empty;
        string s = symbolicLink.Trim();
        if (s.StartsWith(@"\\?\", StringComparison.Ordinal) || s.StartsWith(@"\\.\", StringComparison.Ordinal))
            return s;
        return @"\\.\" + s;
    }

    public static string ReadNullTerminatedUnicode(byte[] buffer, int offset)
    {
        if (offset >= buffer.Length) return string.Empty;
        int end = offset;
        while (end + 1 < buffer.Length)
        {
            if (buffer[end] == 0 && buffer[end + 1] == 0) break;
            end += 2;
        }
        return end > offset ? System.Text.Encoding.Unicode.GetString(buffer, offset, end - offset) : string.Empty;
    }

    public static List<string> ReadMultiSzUnicode(byte[] buffer, int length)
    {
        var result = new List<string>();
        int pos = 0;
        int limit = Math.Min(length, buffer.Length);
        while (pos + 1 < limit)
        {
            int end = pos;
            while (end + 1 < limit && !(buffer[end] == 0 && buffer[end + 1] == 0))
                end += 2;
            if (end == pos) break;
            result.Add(System.Text.Encoding.Unicode.GetString(buffer, pos, end - pos));
            pos = end + 2;
        }
        return result;
    }
}
