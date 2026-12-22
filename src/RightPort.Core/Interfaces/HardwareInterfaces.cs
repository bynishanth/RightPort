using RightPort.Core.Models;

namespace RightPort.Core.Interfaces;

public interface IUsbEnumerator
{
    Task<UsbEnumerationSnapshot> EnumerateAsync(CancellationToken ct = default);
}

public interface IUsbEventMonitor : IDisposable
{
    event EventHandler<UsbChangeEventArgs>? DeviceChanged;
    void Start();
    void Stop();
    bool IsRunning { get; }
}

public sealed class UsbChangeEventArgs : EventArgs
{
    public bool IsArrival { get; init; }
    public bool IsHubEvent { get; init; }
    public string DeviceInterfacePath { get; init; } = "";
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}

public interface ISafeEjectService
{
    Task<SafeEjectResult> RequestSafeEjectAsync(UsbDeviceInfo device, CancellationToken ct = default);
}

public interface IDiskThroughputMonitor : IDisposable
{
    DiskThroughputSample SampleDisk(int diskNumber, string driveLetter);
    void Reset();
}

public interface IUnbufferedFileIO
{
    bool IsSupported { get; }
    IUnbufferedFileHandle OpenRead(string path, bool unbuffered, uint sectorSize);
    IUnbufferedFileHandle OpenWrite(string path, bool unbuffered, bool writeThrough, uint sectorSize);
}

public interface IUnbufferedFileHandle : IDisposable
{
    long Length { get; }
    bool UsedUnbufferedIo { get; }
    int ReadAligned(byte[] buffer, int count);
    void WriteAligned(byte[] buffer, int count);
    void Flush();
    void SeekStart();
}

public interface IStartupService
{
    bool IsEnabled();
    bool SetEnabled(bool enabled, string executablePath);
}

public interface IVendorLookup
{
    string? LookupVendorName(ushort vendorId);
}
