using System.Net;
using System.Net.Sockets;

namespace WpfApp1;

/// <summary>IPv4アドレスとサブネットマスクの検証・変換。</summary>
public static class IpAddressValidator
{
    /// <summary>
    /// 厳密なIPv4形式（0-255が4つ）だけを受け付ける。
    /// IPAddress.TryParse は "192.168.1" のような短縮形も通してしまうため、
    /// オクテット数を先に確認する。
    /// </summary>
    public static bool TryParseIPv4(string? text, out IPAddress address)
    {
        address = IPAddress.None;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Trim().Split('.');
        if (parts.Length != 4) return false;

        foreach (var part in parts)
        {
            // 先行ゼロ（"010"）は8進数と誤解されやすいので弾く。"0"自体は可。
            if (part.Length == 0 || part.Length > 3) return false;
            if (part.Length > 1 && part[0] == '0') return false;
            if (!byte.TryParse(part, out _)) return false;
        }

        if (!IPAddress.TryParse(text.Trim(), out var parsed)) return false;
        if (parsed.AddressFamily != AddressFamily.InterNetwork) return false;

        address = parsed;
        return true;
    }

    /// <summary>
    /// サブネット入力をマスク形式に正規化する。
    /// "255.255.255.0" のほか、"24" "/24" のCIDR表記も受け付ける。
    /// </summary>
    public static bool TryParseSubnet(string? text, out IPAddress mask)
    {
        mask = IPAddress.None;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var trimmed = text.Trim();
        var cidrText = trimmed.StartsWith('/') ? trimmed[1..] : trimmed;
        if (int.TryParse(cidrText, out var prefix))
        {
            if (prefix is < 0 or > 32) return false;
            mask = PrefixToMask(prefix);
            return true;
        }

        if (!TryParseIPv4(trimmed, out var parsed)) return false;
        if (!IsValidMask(parsed)) return false;

        mask = parsed;
        return true;
    }

    /// <summary>1が連続した後に0が連続する形（正しいマスク）かどうか。</summary>
    public static bool IsValidMask(IPAddress mask)
    {
        var value = ToUInt32(mask);
        // 反転すると 0...01...1 になるはず。+1 すると2の冪になる。
        var inverted = ~value;
        return (inverted & (inverted + 1)) == 0;
    }

    public static IPAddress PrefixToMask(int prefix)
    {
        var value = prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);
        return FromUInt32(value);
    }

    public static int MaskToPrefix(IPAddress mask)
    {
        var value = ToUInt32(mask);
        var count = 0;
        while (value != 0)
        {
            count += (int)(value & 1);
            value >>= 1;
        }
        return count;
    }

    /// <summary>2つのアドレスが同じサブネット内かどうか。</summary>
    public static bool IsInSameSubnet(IPAddress a, IPAddress b, IPAddress mask)
        => (ToUInt32(a) & ToUInt32(mask)) == (ToUInt32(b) & ToUInt32(mask));

    /// <summary>ネットワークアドレス／ブロードキャストアドレスかどうか（/31,/32は除く）。</summary>
    public static bool IsNetworkOrBroadcast(IPAddress ip, IPAddress mask)
    {
        var prefix = MaskToPrefix(mask);
        if (prefix >= 31) return false;
        var hostBits = ToUInt32(ip) & ~ToUInt32(mask);
        var allOnes = ~ToUInt32(mask);
        return hostBits == 0 || hostBits == allOnes;
    }

    private static uint ToUInt32(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private static IPAddress FromUInt32(uint value)
        => new(new[]
        {
            (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value,
        });
}
