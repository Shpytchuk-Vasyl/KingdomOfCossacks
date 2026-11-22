using Godot;

namespace KingdomOfCossacks.Camera;

/// <summary>
/// Те, за чим іде камера, коли видно його не там, де стоїть вузол: свій керований воїн у мережевій грі показаний там,
/// де він буде після вже відісланих наказів руху (<see cref="Battle.Unit.FollowPosition"/>).
/// </summary>
public interface IFollowTarget
{
	Vector3 FollowPosition { get; }
}
