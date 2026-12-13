using System.Net;
using System.Net.Sockets;

namespace AnyaAssistant.Plugins.Web.Tools;

/// <summary>Правило «только публичные адреса». Общее для проверки URL и для сокета.</summary>
internal static class PublicAddressPolicy
{
    public static bool IsPublic(IPAddress address)
    {
        // ::ffff:10.0.0.1 — это адрес IPv4. Проверяем его как IPv4.
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) ||
            address.Equals(IPAddress.Any) ||
            address.Equals(IPAddress.IPv6Any) ||
            address.IsIPv6LinkLocal ||
            address.IsIPv6SiteLocal ||
            address.IsIPv6Multicast)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var a = bytes[0];
            var b = bytes[1];

            return a != 0 && a != 10 && a != 127 && a < 224 &&
                   !(a == 100 && b is >= 64 and <= 127) &&
                   !(a == 169 && b == 254) &&
                   !(a == 172 && b is >= 16 and <= 31) &&
                   !(a == 192 && b == 88 && bytes[2] == 99) &&
                   !(a == 192 && b == 168) &&
                   !(a == 192 && b == 0) &&
                   !(a == 192 && b == 2) &&
                   !(a == 198 && b is 18 or 19) &&
                   !(a == 198 && b == 51 && bytes[2] == 100) &&
                   !(a == 203 && b == 0 && bytes[2] == 113);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return (bytes[0] & 0xE0) == 0x20 &&
                   !(bytes[0] == 0x20 && bytes[1] == 2) &&
                   !(bytes[0] == 0x20 && bytes[1] == 1 && bytes[2] < 2) &&
                   !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8);
        }

        return false;
    }
}
