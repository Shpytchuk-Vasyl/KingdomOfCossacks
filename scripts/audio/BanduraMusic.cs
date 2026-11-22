using System;
using Godot;

namespace KingdomOfCossacks.Audio;

/// <summary>
/// Фонова мелодія під бандуру, синтезована з коду. Власна мелодія в українському дорійському
/// ладі (ре – мі – фа – соль-дієз – ля – сі – до), характерному для козацьких дум:
/// угорі мелодія, унизу басові струни-«баси» на кожен такт.
/// </summary>
public static class BanduraMusic
{
	private const float Beat = 0.62f;

	// Ноти ладу в герцах.
	private const float D3 = 146.83f, A3 = 220f, D4 = 293.66f, E4 = 329.63f, F4 = 349.23f, Gs4 = 415.3f,
		A4 = 440f, B4 = 493.88f, C5 = 523.25f, D5 = 587.33f;

	/// <summary>Мелодія: (нота, тривалість у долях). Чотири фрази по 8 доль.</summary>
	private static readonly (float Note, float Beats)[] Melody =
	{
		// Фраза А — розспів угору.
		(D4, 1), (F4, 0.5f), (Gs4, 0.5f), (A4, 1), (A4, 0.5f), (B4, 0.5f),
		(C5, 1), (B4, 0.5f), (A4, 0.5f), (Gs4, 1), (A4, 1),
		// Фраза Б — вершина й спад до тоніки.
		(A4, 0.5f), (B4, 0.5f), (C5, 0.5f), (D5, 0.5f), (C5, 1), (B4, 0.5f), (A4, 0.5f),
		(Gs4, 0.5f), (F4, 0.5f), (E4, 0.5f), (F4, 0.5f), (D4, 2),
		// Фраза А' — те саме, але з іншим закінченням.
		(D4, 1), (F4, 0.5f), (Gs4, 0.5f), (A4, 1), (C5, 0.5f), (B4, 0.5f),
		(A4, 1), (Gs4, 0.5f), (F4, 0.5f), (E4, 1), (A3, 1),
		// Фраза Б' — каденція.
		(D4, 0.5f), (E4, 0.5f), (F4, 0.5f), (Gs4, 0.5f), (A4, 1), (Gs4, 0.5f), (F4, 0.5f),
		(E4, 1), (F4, 0.5f), (E4, 0.5f), (D4, 2),
	};

	public static AudioStreamWav Make()
	{
		float beats = 0;
		foreach (var (_, length) in Melody)
			beats += length;
		float seconds = beats * Beat;

		var output = new float[SoundSynth.Samples(seconds)];
		var random = new Random(1648);

		float time = 0;
		foreach (var (note, length) in Melody)
		{
			SoundSynth.AddString(output, note, time, 0.9f, random, 0.9975f);
			time += length * Beat;
		}

		// Баси: щипок тоніки й квінти на початку кожного такту (дві долі), тихіше за мелодію.
		for (float bar = 0; bar < seconds - 0.1f; bar += Beat * 2)
		{
			SoundSynth.AddString(output, D3, bar, 0.55f, random, 0.998f);
			SoundSynth.AddString(output, A3, bar + Beat, 0.35f, random, 0.997f);
		}

		// Тихий кінець, щоб петля зшивалася без клацання.
		int fade = SoundSynth.Samples(0.3f);
		for (int i = 0; i < fade; i++)
			output[output.Length - 1 - i] *= (float)i / fade;

		return SoundSynth.ToWav(SoundSynth.Normalize(output, 0.6f), loop: true);
	}
}
