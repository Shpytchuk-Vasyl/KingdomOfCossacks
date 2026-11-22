namespace KingdomOfCossacks.Net;

/// <summary>
/// «Мережа» з одного гравця (--net-loopback): накази йдуть тим самим шляхом, що й у мережевій грі, — через хід
/// і з затримкою, — але нікуди не летять. Для автоперевірки lockstep без другого пристрою.
/// </summary>
public sealed class LoopbackTransport : ILockstepTransport
{
	public Lockstep Lockstep { get; set; } = null!;

	public void Submit(long turn, Godot.Collections.Array commands, long hashTurn, uint hash)
	{
		if (Lockstep.Collect(0, turn, commands, hashTurn, hash) is { } bundle)
			Lockstep.ReceiveBundle(turn, bundle, 0);
	}

	public void Poll()
	{
	}
}
