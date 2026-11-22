using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Net;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Перевірка збірки під час під'єднання: та сама версія й дані — хост пускає; інша версія чи інші дані — відмова з
/// поясненням, де видно обидві збірки; відбиток даних залежить від вмісту, а не від порядку файлів, і не бере тест-карт,
/// яких немає в збірці для телефона. Наприкінці — те саме справжнім ENet на 127.0.0.1, а ще хост і гість старшої
/// збірки, без перевірки: гість пояснює, що хост не відповів; хост гостя так і не пускає.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class NetHandshakeTest
{
	private static readonly NetBuild Host = new("0.2", "AAAA1111");

	[TestCase]
	public void SameBuildIsLetIn() =>
		AssertThat(NetBuild.Check(Host, new NetBuild("0.2", "AAAA1111"))).IsEqual(NetMismatch.None);

	[TestCase]
	public void OtherVersionIsRefusedWithBothVersions()
	{
		var guest = new NetBuild("0.1", "AAAA1111");
		AssertThat(NetBuild.Check(Host, guest)).IsEqual(NetMismatch.Version);
		// Версія важить першою: інша версія з іншими даними — однаково «інша версія».
		AssertThat(NetBuild.Check(Host, guest with { Data = "BBBB2222" })).IsEqual(NetMismatch.Version);
		string why = NetBuild.Explain(NetMismatch.Version, Host, guest);
		AssertThat(why).Contains("0.1").Contains("0.2");
	}

	[TestCase]
	public void OtherDataIsRefusedWithItsOwnReason()
	{
		var guest = new NetBuild("0.2", "BBBB2222");
		AssertThat(NetBuild.Check(Host, guest)).IsEqual(NetMismatch.Data);
		string why = NetBuild.Explain(NetMismatch.Data, Host, guest);
		AssertThat(why).Contains("AAAA1111").Contains("BBBB2222");
		AssertThat(why).IsNotEqual(NetBuild.Explain(NetMismatch.Version, Host, guest));
		AssertThat(NetBuild.Explain(NetMismatch.None, Host, guest)).IsEmpty();
	}

	[TestCase]
	public void MessagesSurviveTheWire()
	{
		AssertThat(NetHandshake.Decode(NetHandshake.Encode(Host, refusal: null), out var none)).IsEqual(Host);
		AssertThat(none).IsEqual(NetMismatch.None);
		foreach (var refusal in new[] { NetMismatch.None, NetMismatch.Version, NetMismatch.Data })
		{
			AssertThat(NetHandshake.Decode(NetHandshake.Encode(Host, refusal), out var back)).IsEqual(Host);
			AssertThat(back).IsEqual(refusal);
		}
		// Сміття замість привітання — не збірка.
		AssertThat(NetHandshake.Decode(GD.VarToBytes("hello"), out _)).IsNull();
		AssertThat(NetHandshake.Decode(Array.Empty<byte>(), out _)).IsNull();
	}

	[TestCase]
	public void FingerprintFollowsContentNotOrder()
	{
		var a = ("res://data/a.json", new byte[] { 1, 2, 3 });
		var b = ("res://data/b.json", new byte[] { 4, 5 });
		string fingerprint = NetBuild.Fingerprint(new[] { a, b });
		AssertThat(fingerprint.Length).IsEqual(8);
		AssertThat(NetBuild.Fingerprint(new[] { b, a })).IsEqual(fingerprint);
		AssertThat(NetBuild.Fingerprint(new[] { a, ("res://data/b.json", new byte[] { 4, 6 }) })).IsNotEqual(fingerprint);
		// Той самий вміст в іншому файлі — теж інші дані.
		AssertThat(NetBuild.Fingerprint(new[] { a, ("res://data/c.json", new byte[] { 4, 5 }) })).IsNotEqual(fingerprint);
	}

	[TestCase]
	public void LocalBuildTakesTheShippedDataOnly()
	{
		var files = NetBuild.DataFiles();
		AssertThat(files).Contains("res://data/balance/economy.json", "res://data/balance/free_play.json");
		AssertThat(files.Any(f => f.StartsWith("res://data/test_maps/", StringComparison.Ordinal))).IsFalse();
		// Схеми JSON — лише для редактора: у збірку не йдуть, тож і відбиток їх не бере.
		AssertThat(files.Any(f => f.EndsWith(".schema.json", StringComparison.Ordinal))).IsFalse();
		AssertThat(NetBuild.Local.Version).IsEqual(ProjectSettings.GetSetting("application/config/version").AsString());
		AssertThat(NetBuild.Local.Data.Length).IsEqual(8);
	}

	// ── Справжнім ENet ────────────────────────────────────────────────────────

	/// <summary>Хост і гість на 127.0.0.1, кожен зі своїм SceneMultiplayer, і що кожен з них побачив.</summary>
	private sealed class Wire : IDisposable
	{
		public SceneMultiplayer HostApi { get; } = new();
		public SceneMultiplayer GuestApi { get; } = new();
		public List<string> HostEvents { get; } = new();
		public List<string> GuestEvents { get; } = new();
		public string? Refusal { get; private set; }
		public NetHandshake? HostCheck { get; }
		public NetHandshake? GuestCheck { get; }

		/// <summary>hostBuild чи guestBuild = null — цей бік без перевірки збірки (старша збірка гри).</summary>
		public Wire(NetBuild? hostBuild, NetBuild? guestBuild)
		{
			if (hostBuild is not null)
				HostCheck = new NetHandshake(HostApi, () => hostBuild);
			if (guestBuild is not null)
			{
				GuestCheck = new NetHandshake(GuestApi, () => guestBuild);
				GuestCheck.Refused += why =>
				{
					Refusal = why;
					GuestEvents.Add("refused");
				};
			}
			HostApi.PeerConnected += id => HostEvents.Add("connected");
			HostApi.PeerAuthenticationFailed += id => HostEvents.Add("auth_failed");
			GuestApi.ConnectedToServer += () => GuestEvents.Add("connected");
			GuestApi.ServerDisconnected += () => GuestEvents.Add("server_disconnected");
			GuestApi.ConnectionFailed += () => GuestEvents.Add("connection_failed");

			var hostPeer = new ENetMultiplayerPeer();
			// Лише петля: тест не відкриває гру в мережу й не будить брандмауер.
			hostPeer.SetBindIP("127.0.0.1");
			AssertThat(hostPeer.CreateServer(0, 1)).IsEqual(Error.Ok);
			int port = hostPeer.Host.GetLocalPort();
			AssertThat(port).IsGreater(0);
			HostApi.MultiplayerPeer = hostPeer;
			var guestPeer = new ENetMultiplayerPeer();
			AssertThat(guestPeer.CreateClient("127.0.0.1", port)).IsEqual(Error.Ok);
			GuestApi.MultiplayerPeer = guestPeer;
		}

		/// <summary>Крутити обидва боки, доки done або не мине timeoutMs.</summary>
		public void PollUntil(Func<bool> done, int timeoutMs = 3000)
		{
			var clock = Stopwatch.StartNew();
			while (!done() && clock.ElapsedMilliseconds < timeoutMs)
			{
				HostApi.Poll();
				GuestApi.Poll();
				OS.DelayMsec(2);
			}
		}

		/// <summary>Гість іде сам, як NetSession після відмови.</summary>
		public void GuestLeaves()
		{
			GuestApi.MultiplayerPeer.Close();
			GuestApi.MultiplayerPeer = null;
		}

		public void Dispose()
		{
			foreach (var api in new[] { GuestApi, HostApi })
			{
				api.MultiplayerPeer?.Close();
				api.MultiplayerPeer = null;
			}
		}
	}

	[TestCase]
	public void SameBuildJoinsOverTheWire()
	{
		using var wire = new Wire(Host, Host);
		wire.PollUntil(() => wire.GuestEvents.Contains("connected") && wire.HostEvents.Contains("connected"));
		AssertThat(wire.GuestEvents).Contains("connected");
		AssertThat(wire.HostEvents).Contains("connected");
		AssertThat(wire.Refusal).IsNull();
	}

	[TestCase]
	public void OtherVersionIsTurnedAwayOverTheWire()
	{
		using var wire = new Wire(Host, new NetBuild("0.1", "AAAA1111"));
		wire.PollUntil(() => wire.Refusal is not null);
		AssertThat(wire.Refusal).IsEqual(NetBuild.Explain(NetMismatch.Version, Host, new NetBuild("0.1", "AAAA1111")));
		wire.GuestLeaves();
		wire.PollUntil(() => wire.HostEvents.Count > 0);
		// Хост так і не впустив гостя в гру: для нього це невдала перевірка, а не гравець, що вийшов.
		AssertThat(wire.HostEvents).ContainsExactly("auth_failed");
		AssertThat(wire.GuestEvents).ContainsExactly("refused");
	}

	[TestCase]
	public void OtherDataIsTurnedAwayOverTheWire()
	{
		var guest = new NetBuild("0.2", "BBBB2222");
		using var wire = new Wire(Host, guest);
		wire.PollUntil(() => wire.Refusal is not null);
		AssertThat(wire.Refusal).IsEqual(NetBuild.Explain(NetMismatch.Data, Host, guest));
		AssertThat(wire.GuestEvents).NotContains("connected");
	}

	[TestCase]
	public void HostWithoutTheCheckIsExplained()
	{
		using var wire = new Wire(hostBuild: null, Host);
		wire.GuestApi.AuthTimeout = 0.3;
		wire.PollUntil(() => wire.Refusal is not null);
		AssertThat(wire.Refusal).IsNotNull();
		AssertThat(wire.GuestEvents).NotContains("connected");
	}

	[TestCase]
	public void GuestWithoutTheCheckNeverGetsIn()
	{
		using var wire = new Wire(Host, guestBuild: null);
		wire.HostApi.AuthTimeout = 0.3;
		wire.PollUntil(() => wire.GuestEvents.Contains("server_disconnected"));
		// Гість без перевірки вважає хоста під'єднаним одразу, але хост так його й не пускає: для гостя хост вийшов.
		AssertThat(wire.GuestEvents).Contains("server_disconnected");
		AssertThat(wire.HostEvents).ContainsExactly("auth_failed");
	}
}
