using System.Net;
using System.Net.Sockets;

namespace HrtGame.Net;

/// <summary>
/// A short, text-friendly code that stands for a host's IPv4 address and port, e.g. <c>K7QM-2XPD-4T9R</c>.
/// 7 bytes (address, port, check byte) become 12 characters of an alphabet without look-alike characters.
/// </summary>
public static class JoinCode
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // Crockford base32: no I, L, O, U

    public static string Encode(IPAddress address, int port)
    {
        var ip = address.MapToIPv4().GetAddressBytes();
        var bytes = new byte[7];
        ip.CopyTo(bytes, 0);
        bytes[4] = (byte)(port >> 8);
        bytes[5] = (byte)port;
        bytes[6] = Check(bytes);

        var value = 0UL;
        foreach (var b in bytes)
            value = (value << 8) | b;

        var chars = new char[12];
        for (var i = 11; i >= 0; i--)
        {
            chars[i] = Alphabet[(int)(value & 31)];
            value >>= 5;
        }
        var s = new string(chars);
        return $"{s[..4]}-{s[4..8]}-{s[8..]}";
    }

    public static bool TryDecode(string? text, out IPEndPoint endpoint)
    {
        endpoint = null!;
        if (text is null)
            return false;

        var value = 0UL;
        var count = 0;
        foreach (var raw in text)
        {
            if (raw is '-' or ' ' or '\t' or '\r' or '\n')
                continue;
            var c = char.ToUpperInvariant(raw) switch { 'O' => '0', 'I' or 'L' => '1', var x => x };
            var index = Alphabet.IndexOf(c);
            if (index < 0)
                return false;
            value = (value << 5) | (uint)index;
            count++;
        }
        if (count != 12 || value >> 56 != 0)
            return false;

        var bytes = new byte[7];
        for (var i = 6; i >= 0; i--)
        {
            bytes[i] = (byte)value;
            value >>= 8;
        }
        if (bytes[6] != Check(bytes))
            return false;

        endpoint = new IPEndPoint(new IPAddress(bytes.AsSpan(0, 4)), (bytes[4] << 8) | bytes[5]);
        return true;
    }

    private static byte Check(byte[] bytes)
    {
        var sum = 0x5A;
        for (var i = 0; i < 6; i++)
            sum = (sum * 31 + bytes[i]) & 0xFF;
        return (byte)sum;
    }
}

/// <summary>Finds the addresses a host can hand out.</summary>
public static class AddressFinder
{
    /// <summary>The IPv4 address of the interface used to reach the network (no traffic is sent).</summary>
    public static IPAddress? FindLocal()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect("8.8.8.8", 53);
            return (socket.LocalEndPoint as IPEndPoint)?.Address;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    /// <summary>Asks a public web service for this machine's internet-facing address. Returns null if it can't be found.</summary>
    public static async Task<IPAddress?> FindPublicAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            var text = (await http.GetStringAsync("https://api.ipify.org")).Trim();
            return IPAddress.TryParse(text, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork ? ip : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return null;
        }
    }
}
