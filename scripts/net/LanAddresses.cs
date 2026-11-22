using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Godot;

namespace KingdomOfCossacks.Net;

/// <summary>
/// Адреси цього пристрою в локальних мережах: куди слати оголошення гри і яку адресу показати гравцеві.
/// Оголошення на 255.255.255.255 Windows шле лише в одну мережу — з найменшою метрикою, а це часто віртуальний адаптер
/// (Hyper-V, WSL, VirtualBox), а не Wi-Fi; тому хост шле ще й у широкомовну адресу кожної своєї мережі (192.168.0.255 тощо).
/// Маски бере .NET (<see cref="NetworkInterface"/>); не вийшло (деякі телефони) — адреси з Godot і маска /24.
/// </summary>
public static class LanAddresses
{
	/// <summary>Адреса в одній мережі: назва адаптера, своя адреса, широкомовна адреса цієї мережі.</summary>
	public readonly record struct Lan(string Interface, string Address, string Broadcast);

	/// <summary>Адаптери, які не ведуть до інших пристроїв у кімнаті: віртуальні машини, VPN, мобільний інтернет.</summary>
	private static readonly string[] Unlikely =
	{
		"vethernet", "hyper-v", "virtual", "vmware", "vbox", "wsl", "docker", "tap-", "tun", "vpn",
		"rmnet", "ccmni", "dummy", "bluetooth",
	};

	/// <summary>Усі приватні IPv4-адреси пристрою; першими — ті, що найімовірніше в Wi-Fi з іншими гравцями.</summary>
	public static List<Lan> Find()
	{
		var found = FromDotNet();
		if (found.Count == 0)
			found = FromGodot();
		return found.OrderBy(Rank).ThenBy(l => l.Address, StringComparer.Ordinal).ToList();
	}

	/// <summary>Адреси, які варто показати гравцеві: без віртуальних адаптерів (якщо лишається хоч одна).</summary>
	public static List<string> ForPlayers()
	{
		var all = Find();
		var likely = all.Where(l => !IsUnlikely(l.Interface)).ToList();
		return (likely.Count > 0 ? likely : all).Select(l => l.Address).Distinct().ToList();
	}

	private static List<Lan> FromDotNet()
	{
		var list = new List<Lan>();
		try
		{
			foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
			{
				if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
					continue;
				foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
				{
					var address = unicast.Address;
					if (address.AddressFamily != AddressFamily.InterNetwork || !IsPrivate(address.GetAddressBytes()))
						continue;
					list.Add(new Lan($"{nic.Name} {nic.Description}", address.ToString(), Broadcast(address.GetAddressBytes(), MaskOf(unicast))));
				}
			}
		}
		catch (Exception error) when (error is NetworkInformationException or PlatformNotSupportedException or NotImplementedException
			or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
		{
			GD.Print($"[мережа] адреси з .NET не прочитались ({error.GetType().Name}) — беру з Godot");
			list.Clear();
		}
		return list;
	}

	/// <summary>Маска мережі; невідома чи порожня — /24, як у більшості домашніх роутерів і точок доступу телефонів.</summary>
	private static byte[] MaskOf(UnicastIPAddressInformation unicast)
	{
		try
		{
			var mask = unicast.IPv4Mask?.GetAddressBytes();
			if (mask is { Length: 4 } && mask.Any(b => b != 0))
				return mask;
		}
		catch (Exception error) when (error is PlatformNotSupportedException or NotImplementedException)
		{
			// Деякі платформи не знають масок — тоді /24.
		}
		return new byte[] { 255, 255, 255, 0 };
	}

	private static List<Lan> FromGodot()
	{
		var list = new List<Lan>();
		foreach (var info in IP.GetLocalInterfaces())
		{
			string name = $"{info["name"].AsString()} {info["friendly"].AsString()}";
			foreach (string text in info["addresses"].AsStringArray())
			{
				if (!IPAddress.TryParse(text, out var address) || address.AddressFamily != AddressFamily.InterNetwork
					|| !IsPrivate(address.GetAddressBytes()))
					continue;
				list.Add(new Lan(name, text, Broadcast(address.GetAddressBytes(), new byte[] { 255, 255, 255, 0 })));
			}
		}
		return list;
	}

	/// <summary>Приватні мережі (10/8, 172.16/12, 192.168/16); без 169.254 — це адреса, коли мережі немає.</summary>
	private static bool IsPrivate(byte[] a) =>
		a[0] == 10 || (a[0] == 172 && a[1] >= 16 && a[1] <= 31) || (a[0] == 192 && a[1] == 168);

	private static string Broadcast(byte[] address, byte[] mask)
	{
		var result = new byte[4];
		for (int i = 0; i < 4; i++)
			result[i] = (byte)(address[i] | ~mask[i]);
		return new IPAddress(result).ToString();
	}

	private static bool IsUnlikely(string name)
	{
		string lower = name.ToLowerInvariant();
		return Unlikely.Any(lower.Contains);
	}

	/// <summary>Що раніше в списку: звичайні адаптери перед віртуальними, 192.168 (домашній Wi-Fi) перед 10 і 172.</summary>
	private static int Rank(Lan lan) =>
		(IsUnlikely(lan.Interface) ? 10 : 0) + (lan.Address.StartsWith("192.168.", StringComparison.Ordinal) ? 0
			: lan.Address.StartsWith("10.", StringComparison.Ordinal) ? 1 : 2);
}
