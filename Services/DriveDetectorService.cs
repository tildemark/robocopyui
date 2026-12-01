using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using RoboCopyUI.Models;

namespace RoboCopyUI.Services;

public sealed record DetectedDriveInfo(
    bool Detected,
    string DriveLabel,
    string DisplayText,
    DriveTypeMode RecommendedMode);

/// <summary>
/// Detects whether a Windows destination path resides on an NVMe SSD, SATA SSD, mechanical HDD,
/// USB/removable drive, or network share using native Win32 DeviceIoControl (zero third-party dependencies,
/// no Administrator privileges required).
/// </summary>
public static class DriveDetectorService
{
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint IoctlStorageQueryProperty = 0x002D1400;

    private const int PropertyStandardQuery = 0;
    private const int StorageDeviceProperty = 0;
    private const int StorageDeviceSeekPenaltyProperty = 7;
    private const int StorageDeviceTrimProperty = 8;

    // STORAGE_BUS_TYPE values from winioctl.h
    private const byte BusTypeUsb = 7;
    private const byte BusTypeSata = 11;
    private const byte BusTypeNvme = 17;

    private static readonly ConcurrentDictionary<string, DetectedDriveInfo> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static DetectedDriveInfo Detect(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new DetectedDriveInfo(false, string.Empty, string.Empty, DriveTypeMode.HddOrUsb);
        }

        string trimmed = path.Trim().Trim('"');

        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return new DetectedDriveInfo(
                true,
                "Network",
                "Auto-detected: Network Share",
                DriveTypeMode.HddOrUsb);
        }

        string? root;
        try
        {
            root = Path.GetPathRoot(Path.GetFullPath(trimmed));
        }
        catch
        {
            return new DetectedDriveInfo(false, string.Empty, string.Empty, DriveTypeMode.HddOrUsb);
        }

        if (string.IsNullOrWhiteSpace(root) || root.Length < 2 || root[1] != ':')
        {
            return new DetectedDriveInfo(false, string.Empty, string.Empty, DriveTypeMode.HddOrUsb);
        }

        string driveLetter = root[..2].ToUpperInvariant(); // e.g., "D:"
        return Cache.GetOrAdd(driveLetter, DetectLocalDrive);
    }

    private static DetectedDriveInfo DetectLocalDrive(string driveLetter)
    {
        try
        {
            var driveInfo = new DriveInfo(driveLetter);
            if (driveInfo.DriveType == DriveType.Network)
            {
                return new DetectedDriveInfo(true, driveLetter, $"Auto-detected: Network Drive ({driveLetter})", DriveTypeMode.HddOrUsb);
            }

            if (driveInfo.DriveType == DriveType.Removable)
            {
                return new DetectedDriveInfo(true, driveLetter, $"Auto-detected: USB / Removable ({driveLetter})", DriveTypeMode.HddOrUsb);
            }

            if (driveInfo.DriveType == DriveType.CDRom)
            {
                return new DetectedDriveInfo(true, driveLetter, $"Auto-detected: Optical Drive ({driveLetter})", DriveTypeMode.HddOrUsb);
            }
        }
        catch
        {
            // Continue with DeviceIoControl probe.
        }

        string volumePath = $@"\\.\{driveLetter}";

        // Opening with desiredAccess = 0 allows querying device metadata without Administrator privileges.
        using SafeFileHandle handle = CreateFileW(
            volumePath,
            0,
            FileShareRead | FileShareWrite,
            IntPtr.Zero,
            OpenExisting,
            0,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            return new DetectedDriveInfo(false, driveLetter, string.Empty, DriveTypeMode.HddOrUsb);
        }

        byte? busType = QueryBusType(handle);
        bool? incursSeekPenalty = QuerySeekPenalty(handle);
        bool? trimEnabled = incursSeekPenalty is null ? QueryTrimEnabled(handle) : null;

        if (busType == BusTypeNvme)
        {
            return new DetectedDriveInfo(true, driveLetter, $"Auto-detected: NVMe SSD ({driveLetter})", DriveTypeMode.NvmeSsd);
        }

        if (busType == BusTypeUsb)
        {
            return new DetectedDriveInfo(true, driveLetter, $"Auto-detected: USB Drive ({driveLetter})", DriveTypeMode.HddOrUsb);
        }

        if (incursSeekPenalty == false || trimEnabled == true)
        {
            string label = busType == BusTypeSata
                ? $"Auto-detected: SATA SSD ({driveLetter})"
                : $"Auto-detected: SSD ({driveLetter})";
            return new DetectedDriveInfo(true, driveLetter, label, DriveTypeMode.SataSsd);
        }

        if (incursSeekPenalty == true || trimEnabled == false)
        {
            return new DetectedDriveInfo(true, driveLetter, $"Auto-detected: HDD ({driveLetter})", DriveTypeMode.HddOrUsb);
        }

        return new DetectedDriveInfo(false, driveLetter, string.Empty, DriveTypeMode.HddOrUsb);
    }

    private static byte? QueryBusType(SafeFileHandle handle)
    {
        var query = new StoragePropertyQuery
        {
            PropertyId = StorageDeviceProperty,
            QueryType = PropertyStandardQuery
        };

        byte[] buffer = new byte[1024];
        bool ok = DeviceIoControl(
            handle,
            IoctlStorageQueryProperty,
            ref query,
            Marshal.SizeOf<StoragePropertyQuery>(),
            buffer,
            buffer.Length,
            out uint bytesReturned,
            IntPtr.Zero);

        // STORAGE_DEVICE_DESCRIPTOR.BusType is at byte offset 28.
        if (!ok || bytesReturned < 32)
        {
            return null;
        }

        return buffer[28];
    }

    private static bool? QuerySeekPenalty(SafeFileHandle handle)
    {
        var query = new StoragePropertyQuery
        {
            PropertyId = StorageDeviceSeekPenaltyProperty,
            QueryType = PropertyStandardQuery
        };

        var result = new DeviceSeekPenaltyDescriptor();
        bool ok = DeviceIoControl(
            handle,
            IoctlStorageQueryProperty,
            ref query,
            Marshal.SizeOf<StoragePropertyQuery>(),
            ref result,
            Marshal.SizeOf<DeviceSeekPenaltyDescriptor>(),
            out uint bytesReturned,
            IntPtr.Zero);

        if (!ok || bytesReturned < Marshal.SizeOf<DeviceSeekPenaltyDescriptor>())
        {
            return null;
        }

        return result.IncursSeekPenalty != 0;
    }

    private static bool? QueryTrimEnabled(SafeFileHandle handle)
    {
        var query = new StoragePropertyQuery
        {
            PropertyId = StorageDeviceTrimProperty,
            QueryType = PropertyStandardQuery
        };

        var result = new DeviceTrimDescriptor();
        bool ok = DeviceIoControl(
            handle,
            IoctlStorageQueryProperty,
            ref query,
            Marshal.SizeOf<StoragePropertyQuery>(),
            ref result,
            Marshal.SizeOf<DeviceTrimDescriptor>(),
            out uint bytesReturned,
            IntPtr.Zero);

        if (!ok || bytesReturned < Marshal.SizeOf<DeviceTrimDescriptor>())
        {
            return null;
        }

        return result.TrimEnabled != 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StoragePropertyQuery
    {
        public int PropertyId;
        public int QueryType;
        public byte AdditionalParameters;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceSeekPenaltyDescriptor
    {
        public uint Version;
        public uint Size;
        public byte IncursSeekPenalty;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceTrimDescriptor
    {
        public uint Version;
        public uint Size;
        public byte TrimEnabled;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        ref StoragePropertyQuery lpInBuffer,
        int nInBufferSize,
        [Out] byte[] lpOutBuffer,
        int nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        ref StoragePropertyQuery lpInBuffer,
        int nInBufferSize,
        ref DeviceSeekPenaltyDescriptor lpOutBuffer,
        int nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        ref StoragePropertyQuery lpInBuffer,
        int nInBufferSize,
        ref DeviceTrimDescriptor lpOutBuffer,
        int nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);
}
