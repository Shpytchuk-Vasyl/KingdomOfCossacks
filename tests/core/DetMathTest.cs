using System;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Свої синус, косинус і арктангенс симуляції: однакові на кожному пристрої й не гірші за float з Math —
/// гра поводиться так само, як з Mathf.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class DetMathTest
{
	/// <summary>Розбіжність з Math (double, округлене до float) — не більше кількох одиниць останнього знаку float.</summary>
	private const double Tolerance = 3e-7;

	[TestCase]
	public void SinAndCosMatchMath()
	{
		var random = new Random(137);
		double worst = 0;
		for (int i = 0; i < 100_000; i++)
		{
			float angle = (float)(random.NextDouble() * 200 - 100);
			worst = Math.Max(worst, Math.Abs(DetMath.Sin(angle) - (float)Math.Sin(angle)));
			worst = Math.Max(worst, Math.Abs(DetMath.Cos(angle) - (float)Math.Cos(angle)));
		}
		AssertThat(worst).IsLessEqual(Tolerance);
		AssertThat(DetMath.Sin(0f)).IsEqual(0f);
		AssertThat(DetMath.Cos(0f)).IsEqual(1f);
		AssertThat(DetMath.Sin(Mathf.Pi / 2f)).IsEqual(1f);
	}

	[TestCase]
	public void Atan2MatchesMath()
	{
		var random = new Random(1648);
		double worst = 0;
		for (int i = 0; i < 100_000; i++)
		{
			float y = (float)(random.NextDouble() * 20 - 10);
			float x = (float)(random.NextDouble() * 20 - 10);
			worst = Math.Max(worst, Math.Abs(DetMath.Atan2(y, x) - (float)Math.Atan2(y, x)));
		}
		AssertThat(worst).IsLessEqual(Tolerance);
		AssertThat(DetMath.Atan2(0f, 1f)).IsEqual(0f);
		AssertThat(DetMath.Atan2(1f, 0f)).IsEqual(Mathf.Pi / 2f);
		AssertThat(DetMath.Atan2(0f, -1f)).IsEqual(Mathf.Pi);
		AssertThat(Mathf.IsEqualApprox(DetMath.Atan2(-1f, -1f), -3f * Mathf.Pi / 4f)).IsTrue();
	}

	[TestCase]
	public void VectorHelpersMatchGodot()
	{
		var random = new Random(7);
		for (int i = 0; i < 1000; i++)
		{
			float angle = (float)(random.NextDouble() * 20 - 10);
			var v = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble(), (float)random.NextDouble() - 0.5f);
			AssertThat(DetMath.RotatedY(v, angle).IsEqualApprox(v.Rotated(Vector3.Up, angle))).IsTrue();
			AssertThat(DetMath.Forward(angle).IsEqualApprox(new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)))).IsTrue();
			var w = new Vector3((float)random.NextDouble() - 0.5f, 0, (float)random.NextDouble() - 0.5f);
			AssertThat(Mathf.IsEqualApprox(DetMath.AngleBetween(v, w), v.AngleTo(w), 1e-5f)).IsTrue();
		}
	}
}
