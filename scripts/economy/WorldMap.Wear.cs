using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Протоптана земля (__docs/architecture/rendering.md, «Земля, вода, протоптане»): де жителі ходять, трава витоптується до ґрунту —
/// стежки між хатами, складом і лісом, плями біля дверей і робочих місць складаються самі, без доріг у даних.
/// Нехожене знову заростає: щодня слід блякне (<see cref="WearFade"/>).
/// Слід — окрема текстура (по пікселю на чверть клітинки, як маска місцевості), шейдер землі (shaders/ground.gdshader,
/// wear_mask) фарбує там ґрунт. Лише вигляд: у збереження не йде, на хід гри не впливає.
/// </summary>
public partial class WorldMap
{
	/// <summary>
	/// Скільки сліду дає метр ходи (у текстурі 0–1; прохід через піксель 0,5 м — ~0,02). Жвава вулиця (~20 проходів на
	/// день) витоптується за день-два, рідка стежка (кілька проходів) лишається ледь помітною.
	/// </summary>
	public const float WearPerMeter = 0.04f;
	/// <summary>У скільки разів слід блякне за день: нехожена стежка заростає за ~2 тижні гри (за 5 днів — удвічі).</summary>
	public const float WearFade = 0.85f;
	/// <summary>Як часто слід переноситься в текстуру, с (реального часу): частіше — без різниці на око.</summary>
	private const float WearFlushSeconds = 0.5f;

	private float[] _wear = System.Array.Empty<float>();
	private byte[] _wearBytes = System.Array.Empty<byte>();
	private int _wearWidth, _wearHeight;
	private ImageTexture? _wearTexture;
	private bool _wearDirty;
	private float _wearTimer;

	/// <summary>Текстура сліду для шейдера землі (одноканальна, розмір як у маски місцевості).</summary>
	private ImageTexture CreateWear(int width, int height)
	{
		_wearWidth = width;
		_wearHeight = height;
		_wear = new float[width * height];
		_wearBytes = new byte[width * height];
		_wearTexture = ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.R8, _wearBytes));
		return _wearTexture;
	}

	/// <summary>Слід у точці (0–1) — для тестів.</summary>
	public float WearAt(Vector3 position)
	{
		var (x, y, _, _) = WearPixel(position);
		return x >= 0 && y >= 0 && x < _wearWidth && y < _wearHeight ? _wear[y * _wearWidth + x] : 0f;
	}

	/// <summary>Хтось пройшов meters метрів біля position: слід розкладається на чотири сусідні пікселі (як лінійний фільтр).</summary>
	public void Trample(Vector3 position, float meters)
	{
		if (_wearWidth == 0)
			return;
		var (x, y, fx, fy) = WearPixel(position);
		float amount = meters * WearPerMeter;
		Add(x, y, amount * (1 - fx) * (1 - fy));
		Add(x + 1, y, amount * fx * (1 - fy));
		Add(x, y + 1, amount * (1 - fx) * fy);
		Add(x + 1, y + 1, amount * fx * fy);
		_wearDirty = true;
	}

	/// <summary>Піксель сліду під точкою (лівий верхній із чотирьох) і частки до наступного — центри пікселів у (i + 0,5) / N.</summary>
	private (int X, int Y, float Fx, float Fy) WearPixel(Vector3 position)
	{
		var size = new Vector2(Width + 2 * Margin, Height + 2 * Margin) * TileSize;
		var origin = -size / 2f;
		float u = (position.X - origin.X) / size.X * _wearWidth - 0.5f;
		float v = (position.Z - origin.Y) / size.Y * _wearHeight - 0.5f;
		int x = Mathf.FloorToInt(u), y = Mathf.FloorToInt(v);
		return (x, y, u - x, v - y);
	}

	private void Add(int x, int y, float amount)
	{
		if (x < 0 || y < 0 || x >= _wearWidth || y >= _wearHeight)
			return;
		int i = y * _wearWidth + x;
		_wear[i] = Mathf.Min(_wear[i] + amount, 1f);
	}

	/// <summary>Новий день: слід блякне — нехожене заростає.</summary>
	private void FadeWear()
	{
		for (int i = 0; i < _wear.Length; i++)
			_wear[i] *= WearFade;
		_wearDirty = true;
	}

	public override void _Process(double delta)
	{
		if (!_wearDirty || _wearTexture is null)
			return;
		_wearTimer += RealTimer.Seconds(delta);
		if (_wearTimer < WearFlushSeconds)
			return;
		_wearTimer = 0f;
		_wearDirty = false;
		for (int i = 0; i < _wear.Length; i++)
			_wearBytes[i] = (byte)(_wear[i] * 255f);
		_wearTexture.Update(Image.CreateFromData(_wearWidth, _wearHeight, false, Image.Format.R8, _wearBytes));
	}
}
