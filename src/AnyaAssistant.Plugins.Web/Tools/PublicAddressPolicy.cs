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
            address.Equals(IPAddress.Broadcast) ||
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

            // 0.0.0.0/8 («этот хост»), 10.0.0.0/8, 127.0.0.0/8,
            // 224.0.0.0/4 (multicast) и 240.0.0.0/4 (зарезервировано,
            // включая широковещательный 255.255.255.255).
            if (a is 0 or 10 or 127 || a >= 224)
                return false;

            return !(a == 100 && b is >= 64 and <= 127) &&      // 100.64.0.0/10 — CGNAT
                   !(a == 169 && b == 254) &&                   // 169.254.0.0/16 — link-local
                   !(a == 172 && b is >= 16 and <= 31) &&       // 172.16.0.0/12
                   // IETF Protocol Assignments 192.0.0.0/24 и TEST-NET-1 192.0.2.0/24.
                   // Остальные адреса 192.0.0.0/16 (например, 192.0.1.1, 192.0.3.1)
                   // публичные — блокировать весь /16 нельзя.
                   !(a == 192 && b == 0 && bytes[2] is 0 or 2) &&
                   !(a == 192 && b == 88 && bytes[2] == 99) &&  // 192.88.99.0/24 — 6to4 relay anycast
                   !(a == 192 && b == 168) &&                   // 192.168.0.0/16
                   !(a == 198 && b is 18 or 19) &&              // 198.18.0.0/15 — бенчмарки
                   !(a == 198 && b == 51 && bytes[2] == 100) && // 198.51.100.0/24 — TEST-NET-2
                   !(a == 203 && b == 0 && bytes[2] == 113);    // 203.0.113.0/24 — TEST-NET-3
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // Только глобальный юникаст 2000::/3. ULA fc00::/7, link-local fe80::/10,
            // multicast ff00::/8, ::/128 и ::1 сюда не попадают.
            if ((bytes[0] & 0xE0) != 0x20)
                return false;

            return !(bytes[0] == 0x20 && bytes[1] == 0x02) &&                          // 2002::/16 — 6to4
                   !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] < 2) &&           // 2001::/23 — IETF, включая Teredo
                   !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8) && // 2001:db8::/32 — документация
                   !(bytes[0] == 0x3F && bytes[1] == 0xFF && (bytes[2] & 0xF0) == 0);  // 3fff::/20 — документация (RFC 9637)
        }

        return false;
    }
}
