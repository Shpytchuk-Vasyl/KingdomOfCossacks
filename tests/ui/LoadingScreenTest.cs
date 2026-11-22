using System;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.UI;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Екран завантаження відпускає наперед завантажені моделі, яких карта не взяла, разом з їхніми текстурами: рушій не
/// лишає текстур у кеші ресурсів (так буває, коли вантажити з підпотоками). Проба — сцена з текстурою, якої більше
/// ніщо в грі не вантажить: tests/support/preload_probe.tscn → chaika_2.png.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class LoadingScreenTest
{
	private const string Probe = "res://tests/support/preload_probe.tscn";
	private const string ProbeTexture = "res://assets/models/generated/chaika_2.png";

	[TestCase(Timeout = 60000)]
	public async Task ReleasedPreloadFreesItsTextures()
	{
		AssertThat(ResourceLoader.HasCached(ProbeTexture)).IsFalse();
		AssertThat(LoadingScreen.RequestPreload(Probe)).IsEqual(Error.Ok);
		while (ResourceLoader.LoadThreadedGetStatus(Probe) == ResourceLoader.ThreadLoadStatus.InProgress)
			await ISceneRunner.SyncProcessFrame;
		AssertThat(TakeAndRelease()).IsTrue();

		// Як FadeOut: збирач сміття прибирає обгортку C#, і рушій звільняє сцену й текстуру.
		bool freed = false;
		for (int frame = 0; frame < 120 && !freed; frame++)
		{
			GC.Collect();
			await ISceneRunner.SyncProcessFrame;
			freed = !ResourceLoader.HasCached(Probe) && !ResourceLoader.HasCached(ProbeTexture);
		}
		AssertThat(freed).IsTrue();
	}

	/// <summary>
	/// Забрати завантажене, як екран завантаження, і відпустити. Окремий метод: локальна змінна async-методу жила б
	/// у його стані до кінця тесту й тримала б сцену.
	/// </summary>
	private static bool TakeAndRelease() =>
		ResourceLoader.LoadThreadedGet(Probe) is PackedScene && ResourceLoader.HasCached(ProbeTexture);
}
