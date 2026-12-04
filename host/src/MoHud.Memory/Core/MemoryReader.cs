using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace MoHud.Memory.Core;

/// <summary>
/// 只读内存读取抽象（支持 Win32 实机实现与单元测试内存模拟）。
/// </summary>
public interface IMemoryReader : IDisposable
{
    bool IsAttached { get; }
    int ProcessId { get; }
    bool TryReadBytes(uint address, Span<byte> buffer);
    bool IsReadableAddress(uint address, int size = 4);
    bool IsProcessAlive();
}

public static class MemoryReaderExtensions
{
    public static bool TryReadUInt32(this IMemoryReader reader, uint address, out uint value)
    {
        Span<byte> buf = stackalloc byte[4];
        if (!reader.TryReadBytes(address, buf)) { value = 0; return false; }
        value = BinaryPrimitives.ReadUInt32LittleEndian(buf);
        return true;
    }

    public static bool TryReadInt32(this IMemoryReader reader, uint address, out int value)
    {
        Span<byte> buf = stackalloc byte[4];
        if (!reader.TryReadBytes(address, buf)) { value = 0; return false; }
        value = BinaryPrimitives.ReadInt32LittleEndian(buf);
        return true;
    }

    public static bool TryReadSingle(this IMemoryReader reader, uint address, out float value)
    {
        Span<byte> buf = stackalloc byte[4];
        if (!reader.TryReadBytes(address, buf)) { value = 0; return false; }
        value = BinaryPrimitives.ReadSingleLittleEndian(buf);
        return true;
    }

    public static bool TryReadByte(this IMemoryReader reader, uint address, out byte value)
    {
        Span<byte> buf = stackalloc byte[1];
        if (!reader.TryReadBytes(address, buf)) { value = 0; return false; }
        value = buf[0];
        return true;
    }

    public static bool TryReadRect(this IMemoryReader reader, uint address, out int[] rect)
    {
        Span<byte> buf = stackalloc byte[16];
        if (!reader.TryReadBytes(address, buf))
        {
            rect = [0, 0, 0, 0];
            return false;
        }
        rect =
        [
            BinaryPrimitives.ReadInt32LittleEndian(buf[0..4]),
            BinaryPrimitives.ReadInt32LittleEndian(buf[4..8]),
            BinaryPrimitives.ReadInt32LittleEndian(buf[8..12]),
            BinaryPrimitives.ReadInt32LittleEndian(buf[12..16])
        ];
        return true;
    }

    /// <summary>
    /// 按 4096 页边界安全读取以 0 结尾的 ASCII/UTF-8 字符串。
    /// </summary>
    public static string ReadAsciiString(this IMemoryReader reader, uint address, int maxBytes)
    {
        if (maxBytes <= 0 || !IsPointerRange(address, (uint)maxBytes)) return "";
        var buf = new byte[maxBytes];
        int readTotal = ReadPageSafe(reader, address, buf);
        if (readTotal <= 0) return "";
        int nul = Array.IndexOf(buf, (byte)0, 0, readTotal);
        int len = nul >= 0 ? nul : readTotal;
        return Encoding.ASCII.GetString(buf, 0, len).Trim();
    }

    /// <summary>
    /// 按 4096 页边界安全读取以 0 结尾的 UTF-16LE 宽字符串（兼容 NodeNameType 等 pack(1) 结构）。
    /// </summary>
    public static string ReadUtf16String(this IMemoryReader reader, uint address, int maxChars)
    {
        if (maxChars <= 0 || maxChars > int.MaxValue / 2 || !IsPointerRange(address, (uint)(maxChars * 2))) return "";
        var buf = new byte[maxChars * 2];
        int readTotal = ReadPageSafe(reader, address, buf);
        if (readTotal < 2) return "";
        int chars = readTotal / 2;
        int len = chars;
        for (int i = 0; i < chars; i++)
        {
            if (buf[i * 2] == 0 && buf[i * 2 + 1] == 0)
            {
                len = i;
                break;
            }
        }
        return Encoding.Unicode.GetString(buf, 0, len * 2).Trim();
    }

    public static bool IsPointerRange(uint address, uint length) =>
        address >= 0x10000 && length > 0 && (ulong)address + length <= 1UL << 32;

    public static bool TryReadPointerVector(
        this IMemoryReader reader,
        uint address,
        int maxCount,
        out uint[] pointers,
        int? take = null)
    {
        pointers = [];
        Span<byte> header = stackalloc byte[16]; // Items(+0x04) .. Count(+0x10)
        Span<byte> verify = stackalloc byte[16];
        if (!IsPointerRange(address, 20) || !reader.TryReadBytes(address + YrOffsets.VecItems, header)) return false;
        uint items = BinaryPrimitives.ReadUInt32LittleEndian(header);
        int capacity = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        int count = BinaryPrimitives.ReadInt32LittleEndian(header[12..]);
        if (count < 0 || count > maxCount || capacity < count) return false;
        int size = Math.Min(count, take ?? count);
        var bytes = new byte[size * 4];
        if (size > 0 && (!IsPointerRange(items, (uint)bytes.Length) || !reader.TryReadBytes(items, bytes))) return false;
        if (!reader.TryReadBytes(address + YrOffsets.VecItems, verify) || !header.SequenceEqual(verify)) return false;
        pointers = new uint[size];
        for (int i = 0; i < size; i++) pointers[i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i * 4));
        return true;
    }

    private static int ReadPageSafe(IMemoryReader reader, uint address, byte[] dest)
    {
        int offset = 0;
        while (offset < dest.Length)
        {
            uint cur = address + (uint)offset;
            int toPageEnd = 4096 - (int)(cur & 0xFFF);
            int chunk = Math.Min(dest.Length - offset, toPageEnd);
            if (!reader.TryReadBytes(cur, dest.AsSpan(offset, chunk)))
                break;
            offset += chunk;
        }
        return offset;
    }
}

/// <summary>
/// Win32 纯只读跨进程内存读取器（绝不请求写权限，含 SYNCHRONIZE 保证退出检测准确）。
/// </summary>
public sealed class Win32MemoryReader : IMemoryReader
{
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmRead = 0x0010;
    private const uint Synchronize = 0x00100000;
    private const uint WaitTimeout = 0x00000102;
    private const uint StillActive = 259;
    private const uint MemCommit = 0x1000;
    private const uint PageNoAccess = 0x01;
    private const uint PageGuard = 0x100;

    private nint _handle;

    public bool IsAttached => _handle != 0;
    public int ProcessId { get; private set; }

    public bool Attach(int pid)
    {
        Detach();
        nint h = OpenProcess(ProcessQueryInformation | ProcessVmRead | Synchronize, false, (uint)pid);
        if (h == 0) return false;
        _handle = h;
        ProcessId = pid;
        return true;
    }

    public void Detach()
    {
        if (_handle != 0)
        {
            CloseHandle(_handle);
            _handle = 0;
        }
        ProcessId = 0;
    }

    public bool TryReadBytes(uint address, Span<byte> buffer)
    {
        if (_handle == 0 || !MemoryReaderExtensions.IsPointerRange(address, (uint)buffer.Length)) return false;
        var rented = new byte[buffer.Length];
        if (!ReadProcessMemory(_handle, (nint)address, rented, (nuint)rented.Length, out nuint read)
            || (int)read != rented.Length)
        {
            return false;
        }
        rented.CopyTo(buffer);
        return true;
    }

    public bool IsReadableAddress(uint address, int size = 4)
    {
        if (_handle == 0 || address < 0x10000u) return false;
        if (VirtualQueryEx(_handle, (nint)address, out MemoryBasicInfo info, (nuint)Marshal.SizeOf<MemoryBasicInfo>()) == 0)
            return false;
        if (info.State != MemCommit) return false;
        if ((info.Protect & (PageNoAccess | PageGuard)) != 0) return false;
        ulong regionEnd = (ulong)info.BaseAddress + (ulong)info.RegionSize;
        return (ulong)address + (ulong)size <= regionEnd;
    }

    public bool IsProcessAlive()
    {
        if (_handle == 0) return false;
        uint wait = WaitForSingleObject(_handle, 0);
        if (wait == WaitTimeout) return true;
        if (wait == 0xFFFFFFFFu && GetExitCodeProcess(_handle, out uint code))
            return code == StillActive;
        return false;
    }

    public void Dispose() => Detach();

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInfo
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public nuint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(nint hProcess, nint baseAddress, [Out] byte[] buffer, nuint size, out nuint bytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nuint VirtualQueryEx(nint hProcess, nint lpAddress, out MemoryBasicInfo lpBuffer, nuint dwLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(nint hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(nint hProcess, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint hObject);
}
