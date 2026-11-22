using System;
using Godot;

namespace KingdomOfCossacks.Audio;

public enum Sound
{
	Musket,
	Cannon,
	Explosion,
	Sword,
	Hammer,
	Chime,
	Coin,
	Fanfare,
	Loss,
	Horn,
}

/// <summary>
/// Синтез усіх звуків гри з коду: шум і загасання для пострілів, неспівмірні частоти для металу,
/// алгоритм Карплуса–Стронга для щипкових струн (бандура). Без жодних аудіофайлів.
/// </summary>
public static class SoundSynth
{
	public const int Rate = 22050;

	public static AudioStreamWav Make(Sound sound) => ToWav(sound switch
	{
		Sound.Musket => Musket(),
		Sound.Cannon => Cannon(),
		Sound.Explosion => Explosion(),
		Sound.Sword => Sword(),
		Sound.Hammer => Hammer(),
		Sound.Chime => Chime(),
		Sound.Coin => Coin(),
		Sound.Fanfare => Pluck(new[] { (293.66f, 0f), (369.99f, 0.12f), (440f, 0.24f), (587.33f, 0.36f) }, 1.6f),
		Sound.Loss => Pluck(new[] { (220f, 0f), (174.61f, 0.3f), (146.83f, 0.6f) }, 2f),
		Sound.Horn => Horn(),
		_ => new float[1],
	});

	// ── Бій ────────────────────────────────────────────────────────────────────

	private static float[] Musket()
	{
		var random = new Random(1);
		var output = new float[Samples(0.45f)];
		float body = 0;
		for (int i = 0; i < output.Length; i++)
		{
			float t = (float)i / Rate;
			float noise = Noise(random);
			body += 0.15f * (noise - body);
			output[i] = noise * Decay(t, 0.012f) + body * 2.5f * Decay(t, 0.08f) + Sine(90, t) * 0.6f * Decay(t, 0.05f);
		}
		return Normalize(output, 0.8f);
	}

	private static float[] Cannon()
	{
		var random = new Random(2);
		var output = new float[Samples(1.5f)];
		float rumble = 0;
		double phase = 0;
		for (int i = 0; i < output.Length; i++)
		{
			float t = (float)i / Rate;
			float frequency = Mathf.Lerp(70f, 32f, Mathf.Min(t / 0.6f, 1f));
			phase += Mathf.Tau * frequency / Rate;
			float noise = Noise(random);
			rumble += 0.03f * (noise - rumble);
			output[i] = (float)Math.Sin(phase) * Decay(t, 0.35f) + rumble * 6f * Decay(t, 0.5f) + noise * 0.5f * Decay(t, 0.02f);
		}
		return Normalize(output, 0.95f);
	}

	private static float[] Explosion()
	{
		var random = new Random(3);
		var output = new float[Samples(1.1f)];
		float low = 0;
		for (int i = 0; i < output.Length; i++)
		{
			float t = (float)i / Rate;
			float noise = Noise(random);
			low += 0.06f * (noise - low);
			output[i] = low * 4f * Decay(t, 0.3f) + noise * 0.4f * Decay(t, 0.015f);
		}
		return Normalize(output, 0.85f);
	}

	/// <summary>Дзвін шаблі: неспівмірні частоти, як у металу, і короткий клацок удару.</summary>
	private static float[] Sword()
	{
		var random = new Random(4);
		var output = new float[Samples(0.4f)];
		float[] partials = { 1870, 2960, 4210, 5530 };
		for (int i = 0; i < output.Length; i++)
		{
			float t = (float)i / Rate;
			float ring = 0;
			for (int p = 0; p < partials.Length; p++)
				ring += Sine(partials[p], t) / (p + 1);
			output[i] = ring * Decay(t, 0.12f) + Noise(random) * Decay(t, 0.006f);
		}
		return Normalize(output, 0.55f);
	}

	// ── Місто ──────────────────────────────────────────────────────────────────

	private static float[] Hammer()
	{
		var random = new Random(5);
		var output = new float[Samples(0.14f)];
		float knock = 0;
		for (int i = 0; i < output.Length; i++)
		{
			float t = (float)i / Rate;
			knock += 0.3f * (Noise(random) - knock);
			output[i] = Sine(220, t) * Decay(t, 0.03f) + knock * 1.5f * Decay(t, 0.01f);
		}
		return Normalize(output, 0.5f);
	}

	/// <summary>Дзвіночок: дзвонові обертони (1 : 2 : 2,76 : 5,4) двох нот поспіль.</summary>
	private static float[] Chime()
	{
		var output = new float[Samples(1.4f)];
		float[] ratios = { 1f, 2f, 2.76f, 5.4f };
		foreach (var (frequency, start) in new[] { (880f, 0f), (1174.66f, 0.15f) })
		{
			for (int i = Samples(start); i < output.Length; i++)
			{
				float t = (float)i / Rate - start;
				float bell = 0;
				for (int p = 0; p < ratios.Length; p++)
					bell += Sine(frequency * ratios[p], t) / (p + 1.5f);
				output[i] += bell * Decay(t, 0.5f);
			}
		}
		return Normalize(output, 0.45f);
	}

	private static float[] Coin()
	{
		var output = new float[Samples(0.35f)];
		foreach (var (frequency, start) in new[] { (1567.98f, 0f), (2093f, 0.07f) })
		{
			for (int i = Samples(start); i < output.Length; i++)
			{
				float t = (float)i / Rate - start;
				output[i] += (Sine(frequency, t) + 0.4f * Sine(frequency * 2.4f, t)) * Decay(t, 0.08f);
			}
		}
		return Normalize(output, 0.4f);
	}

	/// <summary>Ріг на тривогу: два протяжні тони з гармоніками, м'яка атака й загасання.</summary>
	private static float[] Horn()
	{
		var output = new float[Samples(1.5f)];
		foreach (var (frequency, start, length) in new[] { (196f, 0f, 0.55f), (146.83f, 0.6f, 0.85f) })
		{
			for (int i = Samples(start); i < Math.Min(Samples(start + length), output.Length); i++)
			{
				float t = (float)i / Rate - start;
				float envelope = Mathf.Min(t / 0.08f, 1f) * Mathf.Min((length - t) / 0.15f, 1f);
				float tone = 0;
				for (int h = 1; h <= 6; h++)
					tone += Sine(frequency * h, t) / (h * h * 0.6f + 0.4f);
				output[i] += tone * envelope;
			}
		}
		return Normalize(output, 0.5f);
	}

	// ── Струни ─────────────────────────────────────────────────────────────────

	/// <summary>Кілька щипків струни (частота, початок у секундах).</summary>
	private static float[] Pluck((float Frequency, float Start)[] notes, float length)
	{
		var output = new float[Samples(length)];
		var random = new Random(6);
		foreach (var (frequency, start) in notes)
			AddString(output, frequency, start, 1f, random);
		return Normalize(output, 0.5f);
	}

	/// <summary>
	/// Струна за Карплусом–Стронгом: лінія затримки довжиною в період, заповнена шумом,
	/// усереднюється сама з собою — високі частоти гаснуть швидше, як у справжньої струни.
	/// </summary>
	public static void AddString(float[] output, float frequency, float start, float volume, Random random, float sustain = 0.996f)
	{
		int period = Math.Max(2, (int)(Rate / frequency));
		var line = new float[period];
		float smooth = 0;
		for (int i = 0; i < period; i++)
		{
			// Трохи згладжений шум — м'якший щипок, ближчий до жильних струн бандури.
			smooth += 0.5f * (Noise(random) - smooth);
			line[i] = smooth;
		}

		int begin = Samples(start);
		int cursor = 0;
		for (int i = begin; i < output.Length; i++)
		{
			int next = (cursor + 1) % period;
			float sample = line[cursor];
			line[cursor] = 0.5f * (line[cursor] + line[next]) * sustain;
			cursor = next;
			output[i] += sample * volume;
		}
	}

	// ── Погода ─────────────────────────────────────────────────────────────────

	/// <summary>
	/// Дощ (Visual.Rain): шелест — шум через фільтр нижніх частот без гулу басів — і рідкі краплі-клацання.
	/// Петля 4 с без шва: хвіст плавно переходить у початок.
	/// </summary>
	public static AudioStreamWav RainLoop()
	{
		var random = new Random(1648);
		int length = Samples(4f);
		int fade = Samples(0.4f);
		var raw = new float[length + fade];
		float low = 0, rumble = 0;
		for (int i = 0; i < raw.Length; i++)
		{
			low += (Noise(random) - low) * 0.2f;
			rumble += (low - rumble) * 0.02f;
			raw[i] = low - rumble;
		}
		int drop = Samples(0.025f);
		for (int k = 0; k < 120; k++)
		{
			int start = random.Next(raw.Length - drop);
			float amplitude = 0.15f + 0.35f * (float)random.NextDouble();
			float frequency = 1500f + 2500f * (float)random.NextDouble();
			for (int j = 0; j < drop; j++)
			{
				float t = (float)j / Rate;
				raw[start + j] += amplitude * Sine(frequency, t) * Decay(t, 0.004f);
			}
		}
		var samples = new float[length];
		Array.Copy(raw, samples, length);
		for (int i = 0; i < fade; i++)
		{
			float w = (float)i / fade;
			samples[i] = raw[i] * w + raw[length + i] * (1 - w);
		}
		return ToWav(Normalize(samples, 0.6f), loop: true);
	}

	// ── Допоміжне ──────────────────────────────────────────────────────────────

	public static AudioStreamWav ToWav(float[] samples, bool loop = false)
	{
		var data = new byte[samples.Length * 2];
		for (int i = 0; i < samples.Length; i++)
		{
			short value = (short)(Mathf.Clamp(samples[i], -1f, 1f) * short.MaxValue);
			data[i * 2] = (byte)(value & 0xff);
			data[i * 2 + 1] = (byte)((value >> 8) & 0xff);
		}

		return new AudioStreamWav
		{
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			MixRate = Rate,
			Stereo = false,
			Data = data,
			LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
			LoopEnd = loop ? samples.Length : 0,
		};
	}

	public static float[] Normalize(float[] samples, float peak)
	{
		float max = 0;
		foreach (float s in samples)
			max = Math.Max(max, Math.Abs(s));
		if (max > 0)
		{
			for (int i = 0; i < samples.Length; i++)
				samples[i] *= peak / max;
		}
		return samples;
	}

	public static int Samples(float seconds) => (int)(seconds * Rate);

	private static float Noise(Random random) => (float)(random.NextDouble() * 2 - 1);

	private static float Sine(float frequency, float t) => Mathf.Sin(Mathf.Tau * frequency * t);

	private static float Decay(float t, float tau) => Mathf.Exp(-t / tau);
}
