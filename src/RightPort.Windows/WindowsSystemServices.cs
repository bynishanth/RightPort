using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using RightPort.Core.Interfaces;
using RightPort.Core.Models;
using static RightPort.Windows.NativeMethods;

namespace RightPort.Windows;

/// <summary>
/// Documented Windows safe removal using CM_Request_Device_EjectW.
/// Never forcefully disconnects drives or terminates applications holding handles.
/// </summary>
public sealed class WindowsSafeEjectService : ISafeEjectService
{
    public Task<SafeEjectResult> RequestSafeEjectAsync(UsbDeviceInfo device, CancellationToken ct = default) =>
        Task.Run(() =>
        {
            if (string.IsNullOrWhiteSpace(device.PnpInstanceId))
            {
                return new SafeEjectResult
                {
                    Success = false,
                    Message = "Windows did not provide a removable device instance ID for this item."
                };
            }

            uint cr = CM_Locate_DevNodeW(out uint devInst, device.PnpInstanceId, 0);
            if (cr != CR_SUCCESS)
            {
                return new SafeEjectResult
                {
                    Success = false,
                    Message = $"Could not locate {device.EffectiveName} in the Windows device tree (status 0x{cr:X})."
                };
            }

            char[] vetoNameBuf = new char[260];
            uint ejectCr = CM_Request_Device_EjectW(devInst, out int vetoType, vetoNameBuf, vetoNameBuf.Length, 0);
            string vetoName = new string(vetoNameBuf).TrimEnd('\0');

            if (ejectCr == CR_SUCCESS)
            {
                return new SafeEjectResult
                {
                    Success = true,
                    Message = $"{device.EffectiveName} is now safe to unplug."
                };
            }

            string vetoTypeText = vetoType switch
            {
                1 => "Legacy device",
                2 => "Pending close",
                3 => "Windows application",
                4 => "Pending unload",
                5 => "Device still in use",
                6 => "Open file handle",
                7 => "Insufficient power",
                8 => "Non-removable device",
                9 => "Driver veto",
                10 => "Unsupported",
                _ => "System veto"
            };

            string detail = vetoType switch
            {
                3 or 6 => $"An open file, folder, or app ({(string.IsNullOrWhiteSpace(vetoName) ? "unknown handle" : vetoName)}) is still using this drive. Close it and try again.",
                5 => "Windows reports the device is currently busy. Wait for active transfers to finish.",
                8 => "Windows marks this USB device as non-removable.",
                _ => $"Windows declined safe removal ({vetoTypeText}{(string.IsNullOrWhiteSpace(vetoName) ? "" : $": {vetoName}")}). Close apps using the drive and retry."
            };

            return new SafeEjectResult
            {
                Success = false,
                Message = detail,
                VetoTypeName = vetoTypeText,
                VetoName = vetoName
            };
        }, ct);
}

/// <summary>
/// Device-level disk throughput monitor using Windows PhysicalDisk performance counters.
/// Instantiated lazily and stopped completely when the Live Activity Widget is hidden so idle CPU stays near 0%.
/// </summary>
public sealed class WindowsDiskThroughputMonitor : IDiskThroughputMonitor
{
    private PerformanceCounter? _readCounter;
    private PerformanceCounter? _writeCounter;
    private PerformanceCounter? _activeCounter;
    private string? _boundInstance;

    public DiskThroughputSample SampleDisk(int diskNumber, string driveLetter)
    {
        try
        {
            string wantedPrefix = diskNumber >= 0 ? $"{diskNumber} " : "";
            string? targetInstance = ResolveInstanceName(wantedPrefix, driveLetter);
            if (string.IsNullOrEmpty(targetInstance))
                return new DiskThroughputSample();

            if (!string.Equals(_boundInstance, targetInstance, StringComparison.OrdinalIgnoreCase))
            {
                Reset();
                _readCounter = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", targetInstance, readOnly: true);
                _writeCounter = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", targetInstance, readOnly: true);
                _activeCounter = new PerformanceCounter("PhysicalDisk", "% Disk Time", targetInstance, readOnly: true);
                // Prime baseline sample (rate counters return 0 on first call)
                _ = _readCounter.NextValue();
                _ = _writeCounter.NextValue();
                _ = _activeCounter.NextValue();
                _boundInstance = targetInstance;
                return new DiskThroughputSample();
            }

            double readMB = _readCounter!.NextValue() / (1024d * 1024d);
            double writeMB = _writeCounter!.NextValue() / (1024d * 1024d);
            double active = Math.Clamp(_activeCounter!.NextValue(), 0, 100);
            return new DiskThroughputSample
            {
                Timestamp = DateTimeOffset.UtcNow,
                ReadMBps = Math.Max(0, readMB),
                WriteMBps = Math.Max(0, writeMB),
                ActivePercent = active
            };
        }
        catch
        {
            Reset();
            return new DiskThroughputSample();
        }
    }

    private static string? ResolveInstanceName(string diskPrefix, string driveLetter)
    {
        var cat = new PerformanceCounterCategory("PhysicalDisk");
        var names = cat.GetInstanceNames();
        if (!string.IsNullOrEmpty(diskPrefix))
        {
            var match = names.FirstOrDefault(n => n.StartsWith(diskPrefix, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        if (!string.IsNullOrWhiteSpace(driveLetter))
        {
            string dl = driveLetter.TrimEnd('\\');
            return names.FirstOrDefault(n => n.Contains(dl, StringComparison.OrdinalIgnoreCase));
        }
        return null;
    }

    public void Reset()
    {
        _readCounter?.Dispose();
        _writeCounter?.Dispose();
        _activeCounter?.Dispose();
        _readCounter = null;
        _writeCounter = null;
        _activeCounter = null;
        _boundInstance = null;
    }

    public void Dispose() => Reset();
}

/// <summary>
/// Windows unbuffered (FILE_FLAG_NO_BUFFERING) + write-through file I/O using VirtualAlloc
/// page-aligned (4 KB+) native buffers so benchmarks measure true storage throughput rather than RAM cache.
/// </summary>
public sealed class WindowsUnbufferedFileIO : IUnbufferedFileIO
{
    public bool IsSupported => OperatingSystem.IsWindows();

    public IUnbufferedFileHandle OpenRead(string path, bool unbuffered, uint sectorSize)
    {
        uint flags = unbuffered ? (FILE_FLAG_NO_BUFFERING | FILE_FLAG_SEQUENTIAL_SCAN) : FILE_FLAG_SEQUENTIAL_SCAN;
        var h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nint.Zero, OPEN_EXISTING, flags, nint.Zero);
        bool actuallyUnbuffered = unbuffered;

        if (h.IsInvalid && unbuffered)
        {
            // Fallback to buffered read if filesystem/virtual volume refuses NO_BUFFERING
            h.Dispose();
            h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nint.Zero, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, nint.Zero);
            actuallyUnbuffered = false;
        }
        if (h.IsInvalid)
            throw new IOException($"Cannot open file for reading (Win32 error {Marshal.GetLastWin32Error()}).");

        return new AlignedFileHandle(h, actuallyUnbuffered, sectorSize);
    }

    public IUnbufferedFileHandle OpenWrite(string path, bool unbuffered, bool writeThrough, uint sectorSize)
    {
        // CREATE_NEW guarantees we NEVER overwrite an existing user file.
        uint flags = FILE_ATTRIBUTE_NORMAL;
        if (unbuffered) flags |= FILE_FLAG_NO_BUFFERING;
        if (writeThrough) flags |= FILE_FLAG_WRITE_THROUGH;

        var h = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ, nint.Zero, CREATE_NEW, flags, nint.Zero);
        bool actuallyUnbuffered = unbuffered;

        if (h.IsInvalid && unbuffered)
        {
            h.Dispose();
            flags = FILE_ATTRIBUTE_NORMAL | (writeThrough ? FILE_FLAG_WRITE_THROUGH : 0);
            h = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ, nint.Zero, CREATE_NEW, flags, nint.Zero);
            actuallyUnbuffered = false;
        }
        if (h.IsInvalid)
            throw new IOException($"Cannot create temporary test file (Win32 error {Marshal.GetLastWin32Error()}).");

        return new AlignedFileHandle(h, actuallyUnbuffered, sectorSize);
    }

    private sealed unsafe class AlignedFileHandle : IUnbufferedFileHandle
    {
        private readonly SafeFileHandle _handle;
        private readonly uint _sectorSize;
        private nint _alignedPtr;
        private nuint _alignedCap;
        private bool _disposed;

        public long Length { get; }
        public bool UsedUnbufferedIo { get; }

        public AlignedFileHandle(SafeFileHandle handle, bool usedUnbuffered, uint sectorSize)
        {
            _handle = handle;
            UsedUnbufferedIo = usedUnbuffered;
            _sectorSize = sectorSize >= 512 ? sectorSize : 4096;
            Length = GetFileSizeEx(_handle, out long sz) ? sz : 0;
        }

        private void EnsureAlignedBuffer(int size)
        {
            uint aligned = (uint)(((size + (int)_sectorSize - 1) / (int)_sectorSize) * (int)_sectorSize);
            if (_alignedPtr != nint.Zero && _alignedCap >= aligned) return;
            if (_alignedPtr != nint.Zero)
                VirtualFree(_alignedPtr, 0, MEM_RELEASE);
            _alignedPtr = VirtualAlloc(nint.Zero, aligned, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
            if (_alignedPtr == nint.Zero)
                throw new OutOfMemoryException("VirtualAlloc failed allocating sector-aligned benchmark buffer.");
            _alignedCap = aligned;
        }

        public int ReadAligned(byte[] buffer, int count)
        {
            EnsureAlignedBuffer(count);
            if (!ReadFile(_handle, (void*)_alignedPtr, (uint)count, out uint read, nint.Zero))
                throw new IOException($"Read failed (Win32 error {Marshal.GetLastWin32Error()}). The device may have been disconnected.");
            if (read > 0)
                Marshal.Copy(_alignedPtr, buffer, 0, (int)read);
            return (int)read;
        }

        public void WriteAligned(byte[] buffer, int count)
        {
            EnsureAlignedBuffer(count);
            Marshal.Copy(buffer, 0, _alignedPtr, count);
            if (!WriteFile(_handle, (void*)_alignedPtr, (uint)count, out uint written, nint.Zero) || written != count)
                throw new IOException($"Write failed (Win32 error {Marshal.GetLastWin32Error()}). The device may have been disconnected.");
        }

        public void Flush() => FlushFileBuffers(_handle);

        public void SeekStart() => SetFilePointerEx(_handle, 0, out _, 0);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_alignedPtr != nint.Zero)
            {
                VirtualFree(_alignedPtr, 0, MEM_RELEASE);
                _alignedPtr = nint.Zero;
            }
            _handle.Dispose();
        }
    }
}

/// <summary>
/// Manages per-user launch-at-startup via HKCU\...\Run (requires no administrator rights).
/// </summary>
public sealed class WindowsStartupService : IStartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "RightPort";

    public bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch { return false; }
    }

    public bool SetEnabled(bool enabled, string executablePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (enabled)
                key.SetValue(ValueName, $"\"{executablePath}\" --tray");
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            return true;
        }
        catch { return false; }
    }
}

public static class WindowsAppPaths
{
    public static string DataDirectory
    {
        get
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RightPort");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string DatabasePath => Path.Combine(DataDirectory, "rightport.db");
    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string SaltPath => Path.Combine(DataDirectory, "salt.bin");

    public static byte[] LoadOrCreateSalt()
    {
        string path = SaltPath;
        if (File.Exists(path))
        {
            byte[] existing = File.ReadAllBytes(path);
            if (existing.Length >= 16) return existing;
        }
        byte[] fresh = RightPort.Core.Services.DeviceIdentityService.CreateRandomSalt();
        File.WriteAllBytes(path, fresh);
        return fresh;
    }

    public static void DeleteAllLocalData()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RightPort");
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
    }
}
