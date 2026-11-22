using System;
using Godot;

namespace KingdomOfCossacks.Net;

/// <summary>
/// Перевірка збірки під час під'єднання — автентифікацією <see cref="SceneMultiplayer"/>, ще до того, як гість
/// стане в лобі. Гість шле хостові свою збірку (<see cref="NetBuild"/>), хост звіряє її (<see cref="NetBuild.Check"/>)
/// і відповідає своєю збіркою й рішенням. Пустив — обидва завершують автентифікацію, і далі все як завжди:
/// ConnectedToServer, Hello, лобі. Не пустив — гість отримує пояснення (<see cref="Refused"/>) і сам закриває
/// з'єднання; не закриє — хост відкине його за <see cref="TimeoutSeconds"/>.
/// Автентифікація, а не RPC: RPC іншої збірки може не дійти (інший набір методів у NetSession), а повідомлення
/// автентифікації не залежать ні від вузлів, ні від скриптів. Тому й формат повідомлень — словник Godot з ключами,
/// які не можна міняти: його читають і старші, і новіші збірки.
/// </summary>
public sealed class NetHandshake
{
	/// <summary>
	/// Скільки секунд гість і хост чекають одне одного. Wi-Fi телефона з енергозбереженням тримає пакети до 0,3 с, а
	/// обмін — півтора обороти; із запасом. Хост, що не відповів за цей час, — найпевніше, збірка без перевірки.
	/// </summary>
	public const double TimeoutSeconds = 5;

	private const string VersionKey = "version";
	private const string DataKey = "data";
	/// <summary>Лише у відповіді хоста: "" — пустив, "version" чи "data" — чому ні.</summary>
	private const string RefusalKey = "refusal";

	private readonly SceneMultiplayer _multiplayer;
	private readonly Func<NetBuild> _local;
	/// <summary>Гість: хост уже відмовив — далі обрив з'єднання не пояснюємо вдруге.</summary>
	private bool _refused;

	/// <summary>local — збірка цього пристрою; береться лише тоді, коли хтось під'єднується.</summary>
	public NetHandshake(SceneMultiplayer multiplayer, Func<NetBuild> local)
	{
		ArgumentNullException.ThrowIfNull(multiplayer);
		_multiplayer = multiplayer;
		_local = local;
		multiplayer.AuthTimeout = TimeoutSeconds;
		multiplayer.AuthCallback = Callable.From<long, byte[]>(OnAuth);
		multiplayer.PeerAuthenticating += OnAuthenticating;
		multiplayer.PeerAuthenticationFailed += OnAuthenticationFailed;
	}

	/// <summary>
	/// Гість: хост не пустив чи не відповів — пояснення гравцеві. Приходить посеред <c>Multiplayer.Poll</c>, тож
	/// з'єднання закривати не тут, а відкладено.
	/// </summary>
	public event Action<string>? Refused;

	// Гість бачить лише хоста (id 1), а хост — лише гостей; тож хто ми, видно з того, хто на тому боці.
	private void OnAuthenticating(long id)
	{
		if (id != 1)
			return;
		_refused = false;
		_multiplayer.SendAuth(1, Encode(_local(), refusal: null));
	}

	private void OnAuth(long id, byte[] data)
	{
		if (id == 1)
			OnHostReply(data);
		else
			OnGuestHello((int)id, data);
	}

	/// <summary>Хост: гість прислав свою збірку — пустити чи ні.</summary>
	private void OnGuestHello(int id, byte[] data)
	{
		var local = _local();
		var guest = Decode(data, out _);
		var mismatch = guest is null ? NetMismatch.Version : NetBuild.Check(local, guest);
		GD.Print($"[мережа] гість {id}: версія {guest?.Version ?? "?"}, дані {guest?.Data ?? "?"} — " +
			(mismatch == NetMismatch.None ? "пускаємо" : $"не пускаємо ({mismatch}; у нас {local.Version}, {local.Data})"));
		_multiplayer.SendAuth(id, Encode(local, mismatch));
		if (mismatch == NetMismatch.None)
			_multiplayer.CompleteAuth(id);
	}

	/// <summary>Гість: хост відповів своєю збіркою й рішенням.</summary>
	private void OnHostReply(byte[] data)
	{
		var host = Decode(data, out var mismatch);
		if (host is not null && mismatch == NetMismatch.None)
		{
			_multiplayer.CompleteAuth(1);
			return;
		}
		// Відповіді не розібрати — це точно інша збірка.
		host ??= new NetBuild("?", "?");
		if (mismatch == NetMismatch.None)
			mismatch = NetMismatch.Version;
		_refused = true;
		string why = NetBuild.Explain(mismatch, host, _local());
		GD.Print($"[мережа] хост не пустив у гру: {why}");
		Refused?.Invoke(why);
	}

	private void OnAuthenticationFailed(long id)
	{
		if (id != 1 || _refused)
			return;
		_refused = true;
		GD.Print("[мережа] хост не відповів на перевірку версії");
		Refused?.Invoke(Text.Tr("Хост не відповів на перевірку версії гри. Можливо, у хоста стара версія — оновіть гру на всіх пристроях"));
	}

	/// <summary>Збірка, а у відповіді хоста — ще й рішення (refusal = null — це привітання гостя).</summary>
	public static byte[] Encode(NetBuild build, NetMismatch? refusal)
	{
		ArgumentNullException.ThrowIfNull(build);
		var message = new Godot.Collections.Dictionary { [VersionKey] = build.Version, [DataKey] = build.Data };
		if (refusal is { } mismatch)
		{
			message[RefusalKey] = mismatch switch
			{
				NetMismatch.None => "",
				NetMismatch.Data => "data",
				_ => "version",
			};
		}
		return GD.VarToBytes(message);
	}

	/// <summary>
	/// Збірка з повідомлення (null — не розібрати) і рішення хоста. Невідома причина відмови — як інша версія:
	/// так новіша збірка хоста може відмовляти й з причин, яких ця не знає.
	/// </summary>
	public static NetBuild? Decode(byte[] data, out NetMismatch refusal)
	{
		refusal = NetMismatch.None;
		if (data is null || data.Length == 0 || GD.BytesToVar(data) is not { VariantType: Variant.Type.Dictionary } variant)
			return null;
		var message = variant.AsGodotDictionary();
		if (!message.TryGetValue(VersionKey, out var version) || !message.TryGetValue(DataKey, out var fingerprint))
			return null;
		if (message.TryGetValue(RefusalKey, out var reason))
		{
			refusal = reason.AsString() switch
			{
				"" => NetMismatch.None,
				"data" => NetMismatch.Data,
				_ => NetMismatch.Version,
			};
		}
		return new NetBuild(version.AsString(), fingerprint.AsString());
	}
}
