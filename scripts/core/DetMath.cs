using System;
using Godot;

namespace KingdomOfCossacks;

/// <summary>
/// Синус, косинус і арктангенс для симуляції — однакові до біта на кожному пристрої. Mathf.Sin / Cos / Atan2
/// (і Vector3.Rotated, AngleTo, Basis з кута) кличуть системну бібліотеку математики, а вона різна: на Android 8.1 одна,
/// на Android 14 інша, на Windows — третя, і результат буває різним в останньому знаку. Для мережевої гри (lockstep)
/// цього досить: кути воїнів розходяться на копійки, а за кілька хвилин — інший влучив, інший загинув, і копії гри
/// вже про різне. Тут лише додавання, множення й ділення в double (IEEE, однакові всюди), тож і результат однаковий.
/// Точність — повна для float (многочлени fdlibm), тож поведінка гри та сама, що з Mathf.
/// </summary>
public static class DetMath
{
	// π/2 = PiO2Hi + PiO2Lo: точне зведення кута до [−π/4, π/4] (Коді — Вейт).
	private const double PiO2Hi = 1.57079632673412561417e+00;
	private const double PiO2Lo = 6.07710050650619224932e-11;
	private const double TwoOverPi = 6.36619772367581382433e-01;

	// Многочлени fdlibm (__kernel_sin, __kernel_cos) на [−π/4, π/4].
	private const double S1 = -1.66666666666666324348e-01;
	private const double S2 = 8.33333333332248946124e-03;
	private const double S3 = -1.98412698298579493134e-04;
	private const double S4 = 2.75573137070700676789e-06;
	private const double S5 = -2.50507602534068634195e-08;
	private const double S6 = 1.58969099521155010221e-10;
	private const double C1 = 4.16666666666666019037e-02;
	private const double C2 = -1.38888888888741095749e-03;
	private const double C3 = 2.48015872894767294178e-05;
	private const double C4 = -2.75573143513906633035e-07;
	private const double C5 = 2.08757232129817482790e-09;
	private const double C6 = -1.13596475577881948265e-11;

	private const double Sqrt3 = 1.73205080756887719318e+00;
	private const double PiO6 = 5.23598775598298815659e-01;
	private const double PiO2 = 1.57079632679489655800e+00;
	private const double Pi = 3.14159265358979311600e+00;
	/// <summary>tg(π/12): менші аргументи арктангенс рахує рядом напряму.</summary>
	private const double TanPiO12 = 2.67949192431122696e-01;

	public static float Sin(float angle)
	{
		SinCos(angle, out double sin, out _);
		return (float)sin;
	}

	public static float Cos(float angle)
	{
		SinCos(angle, out _, out double cos);
		return (float)cos;
	}

	/// <summary>Кут вектора (y, x), як Mathf.Atan2: від −π до π.</summary>
	public static float Atan2(float y, float x) => (float)Atan2(y, (double)x);

	/// <summary>Напрям за кутом повороту навколо Y (вперед — +Z), як new Vector3(Sin(yaw), 0, Cos(yaw)).</summary>
	public static Vector3 Forward(float yaw)
	{
		SinCos(yaw, out double sin, out double cos);
		return new Vector3((float)sin, 0, (float)cos);
	}

	/// <summary>Вектор, повернутий навколо Y на кут (як v.Rotated(Vector3.Up, angle)).</summary>
	public static Vector3 RotatedY(Vector3 v, float angle)
	{
		SinCos(angle, out double sin, out double cos);
		return new Vector3((float)(v.X * cos + v.Z * sin), v.Y, (float)(v.Z * cos - v.X * sin));
	}

	/// <summary>Кут між двома напрямками (як a.AngleTo(b)): від 0 до π.</summary>
	public static float AngleBetween(Vector3 a, Vector3 b) => (float)Atan2(a.Cross(b).Length(), (double)a.Dot(b));

	private static void SinCos(double x, out double sin, out double cos)
	{
		if (double.IsNaN(x) || double.IsInfinity(x))
		{
			sin = cos = double.NaN;
			return;
		}
		double k = Math.Round(x * TwoOverPi);
		double r = x - k * PiO2Hi - k * PiO2Lo;
		double z = r * r;
		double s = r + r * z * (S1 + z * (S2 + z * (S3 + z * (S4 + z * (S5 + z * S6)))));
		double c = 1.0 - 0.5 * z + z * z * (C1 + z * (C2 + z * (C3 + z * (C4 + z * (C5 + z * C6)))));
		switch ((long)k & 3)
		{
			case 0:
				sin = s;
				cos = c;
				break;
			case 1:
				sin = c;
				cos = -s;
				break;
			case 2:
				sin = -s;
				cos = -c;
				break;
			default:
				sin = -c;
				cos = s;
				break;
		}
	}

	private static double Atan2(double y, double x)
	{
		if (double.IsNaN(x) || double.IsNaN(y))
			return double.NaN;
		if (x == 0)
			return y > 0 ? PiO2 : y < 0 ? -PiO2 : 0;
		double atan = Atan(y / x);
		if (x > 0)
			return atan;
		return y >= 0 ? atan + Pi : atan - Pi;
	}

	private static double Atan(double t)
	{
		bool negative = t < 0;
		if (negative)
			t = -t;
		double offset = 0;
		bool inverted = t > 1;
		if (inverted)
			t = 1 / t;
		if (t > TanPiO12)
		{
			// atg(t) = π/6 + atg((t√3 − 1) / (t + √3)): аргумент стає не більшим за tg(π/12).
			t = (t * Sqrt3 - 1) / (t + Sqrt3);
			offset = PiO6;
		}
		// Ряд t − t³/3 + t⁵/5 − …: |t| ≤ 0,268, тож 15 членів дають повну точність double.
		double z = t * t;
		double sum = 0;
		for (int n = 29; n >= 3; n -= 2)
			sum = z * ((((n - 1) / 2 & 1) == 0 ? 1.0 : -1.0) / n + sum);
		double result = offset + t + t * sum;
		if (inverted)
			result = PiO2 - result;
		return negative ? -result : result;
	}
}
