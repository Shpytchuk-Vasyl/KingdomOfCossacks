using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Audio;

/// <summary>
/// Звук гри (автозавантаження, живе між сценами): фонова музика під бандуру й звукові ефекти.
/// Ефекти з позицією звучать у 3D і тихішають з відстанню від камери.
/// Звуки синтезуються при першому використанні й кешуються.
/// </summary>
public partial class AudioManager : Node, ISettingsListener
{
	private static readonly RandomNumberGenerator PitchRandom = new();

	private const int MaxSimultaneous = 6;
	private const float MusicVolumeDb = -9f;

	private static readonly Dictionary<Sound, float> VolumeDb = new()
	{
		[Sound.Musket] = -6f,
		[Sound.Cannon] = 0f,
		[Sound.Explosion] = -2f,
		[Sound.Sword] = -8f,
		[Sound.Hammer] = -10f,
		[Sound.Chime] = -6f,
		[Sound.Coin] = -6f,
		[Sound.Fanfare] = -3f,
		[Sound.Loss] = -3f,
		// Ріг протяжний — його середня гучність найвища, тож він тихіший за решту.
		[Sound.Horn] = -11f,
	};

	public static AudioManager? Instance { get; private set; }

	private readonly Dictionary<Sound, AudioStreamWav> _streams = new();
	private readonly Dictionary<Sound, int> _playing = new();
	private AudioStreamPlayer _music = null!;

	public override void _Ready()
	{
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;
		var timer = System.Diagnostics.Stopwatch.StartNew();
		_music = new AudioStreamPlayer { Stream = BanduraMusic.Make(), VolumeDb = MusicVolumeDb };
		GD.Print($"[звук] мелодію синтезовано за {timer.ElapsedMilliseconds} мс");
		AddChild(_music);
		AddToGroup(ISettingsListener.Group);
		ApplySettings();

		if (CommandLine.Value("--dump-sounds") is { } dump)
			DumpSounds(dump);
	}

	/// <summary>
	/// Для перевірки без навушників: записує всі звуки й мелодію у WAV і друкує тривалість,
	/// пік, середню гучність і частоту перетинів нуля (грубо — «яскравість» звуку).
	/// </summary>
	private void DumpSounds(string directory)
	{
		DirAccess.MakeDirRecursiveAbsolute(directory);
		var all = new List<(string Name, AudioStreamWav Stream)> { ("music", (AudioStreamWav)_music.Stream) };
		foreach (var sound in System.Enum.GetValues<Sound>())
			all.Add((sound.ToString().ToLowerInvariant(), SoundSynth.Make(sound)));

		foreach (var (name, stream) in all)
		{
			stream.SaveToWav($"{directory}/{name}.wav");
			var data = stream.Data;
			int count = data.Length / 2;
			double sum = 0;
			int peak = 0, crossings = 0;
			short previous = 0;
			for (int i = 0; i < count; i++)
			{
				short sample = (short)(data[i * 2] | data[i * 2 + 1] << 8);
				peak = System.Math.Max(peak, System.Math.Abs((int)sample));
				sum += (double)sample * sample;
				if (i > 0 && (sample >= 0) != (previous >= 0))
					crossings++;
				previous = sample;
			}
			double seconds = (double)count / SoundSynth.Rate;
			double rms = System.Math.Sqrt(sum / count) / short.MaxValue;
			GD.Print($"[звук] {name,-9} {seconds,5:0.00} с  пік {peak / (double)short.MaxValue:0.00}  середня {rms:0.000}  перетинів нуля {crossings / seconds / 2,6:0} Гц");
		}
		GetTree().Quit();
	}

	/// <summary>Музика й гучність — з налаштувань гравця (Settings), одразу.</summary>
	public void ApplySettings()
	{
		bool on = Settings.MusicEnabled && Settings.MusicVolume > 0f;
		_music.VolumeDb = MusicVolumeDb + Mathf.LinearToDb(Mathf.Max(Settings.MusicVolume, 0.001f));
		if (on && !_music.Playing)
			_music.Play();
		else if (!on && _music.Playing)
			_music.Stop();
	}

	/// <summary>Програти ефект. at — точка у світі (тоді звук тихішає з відстанню), null — «у вухо».</summary>
	public static void Play(Sound sound, Vector3? at = null) => Instance?.PlayInternal(sound, at);

	private void PlayInternal(Sound sound, Vector3? at)
	{
		// Не більше кількох однакових звуків одночасно: інакше залп у великому бою — суцільний шум.
		if (_playing.GetValueOrDefault(sound) >= MaxSimultaneous)
			return;

		if (!_streams.TryGetValue(sound, out var stream))
		{
			stream = SoundSynth.Make(sound);
			_streams[sound] = stream;
		}

		float level = Settings.SoundVolume;
		if (level <= 0f)
			return;
		float volume = VolumeDb.GetValueOrDefault(sound) + Mathf.LinearToDb(level);
		// Свій генератор: звук не бере кидків у гри — інакше мережева гра (lockstep) розійшлася б між пристроями.
		float pitch = PitchRandom.RandfRange(0.92f, 1.08f);
		Node player;
		if (at is { } position)
		{
			var player3D = new AudioStreamPlayer3D
			{
				Stream = stream,
				VolumeDb = volume,
				PitchScale = pitch,
				UnitSize = 25f,
				MaxDistance = 150f,
				Position = position,
			};
			player3D.Finished += () => Finish(sound, player3D);
			player = player3D;
			AddChild(player);
			player3D.Play();
		}
		else
		{
			var player2D = new AudioStreamPlayer { Stream = stream, VolumeDb = volume, PitchScale = pitch };
			player2D.Finished += () => Finish(sound, player2D);
			player = player2D;
			AddChild(player);
			player2D.Play();
		}
		_playing[sound] = _playing.GetValueOrDefault(sound) + 1;
	}

	private void Finish(Sound sound, Node player)
	{
		_playing[sound] = System.Math.Max(0, _playing.GetValueOrDefault(sound) - 1);
		player.QueueFree();
	}
}
