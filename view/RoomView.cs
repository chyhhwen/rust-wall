using System;
using System.Collections.Generic;
using Godot;
using static Sprites;

// 房間和裡面的東西。只讀遊戲狀態，不改規則。
// 分五個檔：這裡是主角站哪裡、粒子和光；Behind 畫背景和牆；Things 畫會動的東西；Motion 是動作的重量和鏡頭；Veil 是轉場。
public partial class RoomView : Node2D
{
	const int Tile = 16;
	const int W = 480, H = 270; // 規則裡一個畫面是 272 高，上下各少畫 1 像素，放大四倍剛好是 1920 x 1080
	static readonly Color Rust = new("#9c532c"), RustLit = new("#d08c5a"), Glow = new("#ffe594"), Steel = new("#74736e"), Dark = new("#362f2b");
	static readonly Color Red = new("#cd6442"), Teal = new("#8fae62"), Ink = new("#2e201b");
	static readonly string[] Work = ["轉開總閥", "關上總閥（按住）", "看一看", "敲管子"]; // 這幾件事會蹲下來做

	class Bit
	{
		public double X, Y, Vx, Vy, T, Life, Size, Pull;
		public Color Color;
	}

	public Game Game;
	internal double Still; // 站著不動多久了
	bool _calm; // 系統設定要求少一點動態時，畫面不晃
	double _t;
	double _aside; // 修東西時往旁邊站幾像素
	Vector2 _foot; // 主角畫在哪（腳底中間）
	int _face = 1;
	bool _walking; // 正要走到旁邊，或走回來
	bool _held; // 上一格就抓著深閥
	(Room Room, int Broken) _tilesOf;
	readonly List<Bit> _bits = [];

	Node2D _back, _world, _behind, _tiles, _things;
	ShaderMaterial _light;
	Hud _hud;
	Sound _sound;

	public override void _Ready()
	{
		Visible = false; // 還在標題
		_hud = GetNode<Hud>("../Hud");
		_sound = GetNode<Sound>("../Sound");
		_calm = DisplayServer.AccessibilityShouldReduceAnimation() == 1;
		_back = GetNode<Node2D>("Back");
		_world = GetNode<Node2D>("World");
		_behind = GetNode<Node2D>("World/Behind");
		_tiles = GetNode<Node2D>("World/Tiles");
		_things = GetNode<Node2D>("World/Things");
		_light = (ShaderMaterial)GetNode<ColorRect>("Light").Material;
		_back.Draw += DrawBack;
		_behind.Draw += DrawBehind;
		_tiles.Draw += DrawTiles;
		_things.Draw += DrawThings;
		_top = new Node2D { ZIndex = 10 };
		_top.Draw += DrawVeil;
		AddChild(_top);
	}

	public override void _Process(double delta)
	{
		Visible = Game != null;
		if (Game == null)
			return;
		_t += delta;
		WatchActs(delta);
		_top.QueueRedraw();
		if (StepVeil(delta))
			return;
		if (Game.Mode is not (Mode.Pause or Mode.Map))
		{
			Still = Game.Hero.Ground && Math.Abs(Game.Hero.Vx) < 1 ? Still + delta : 0;
			Sense(delta);
			Place(delta);
			MoveBits(delta);
			_drain += delta;
			if (_drain > 1.5)
				_flood = 0;
		}
		Aim();
		_world.Position = -Cam();
		var now = (Game.Room, Game.Broken.Count);
		if (now != _tilesOf) // 牆不會動，換房間或鏽牆碎了才重畫
		{
			_tilesOf = now;
			_tiles.QueueRedraw();
		}
		_back.QueueRedraw();
		_behind.QueueRedraw();
		_things.QueueRedraw();
		SetLight();
	}

	// 主角畫在哪裡、朝哪邊。跟規則裡的位置只差兩種時候：做事時站到旁邊；講話和倒下時一定站在地上
	void Place(double delta)
	{
		var h = Game.Hero;
		_face = h.Face;
		var hold = Game.Valve?.State == ValveState.Hold;
		if (hold && !_held) // 規則按下去就把人搬到閥前面，這段先扣掉，再慢慢走過去
			_aside += _wasX - h.MidX;
		_held = hold;
		_wasX = h.MidX;
		double? to = null;
		if (hold)
			to = Corner().X + 30 * Tile + 8 - 27 - h.MidX;
		else if (IsWorking() || Straining)
			foreach (var m in Game.World.Markers)
			{
				var x = m.Tx * Tile + 8;
				if (m.Room != Game.Room || m.Ch is not ('V' or 'W' or 'P' or 'T') || Math.Abs(x - h.MidX) >= 40)
					continue;
				if (m.Ch == 'T') // 從左邊往右推，手一直在桿子上
				{
					_face = 1;
					to = x + (_click > 0 ? 0 : -27) - h.MidX;
				}
				else if (Straining || (x - h.MidX) * _face > -6) // 已經走過頭、背對著的就不挪
					to = x - _face * (Straining ? 25 : 20) - h.MidX;
			}
		_reel += delta;
		if (hold || Game.Mode == Mode.Play && (!h.Ground || h.Swing > 0 || Math.Abs(h.Vx) >= 20)) // 玩家自己動了，就不用等他站穩
			_reel = Settled;
		if (_reel < ReelSecs)
			(_aside, _walking) = (_reelFrom - _face * ReelBack(), false);
		else
		{
			_aside = Mathf.MoveToward(_aside, to ?? 0, delta * ((to == null || Straining) && _reel >= Settled ? 240 : 90));
			_walking = _aside != (to ?? 0);
			if (!_walking)
				_reel = Settled;
		}
		if (_walking && Math.Abs(h.Vx) < 20 && h.Swing <= 0 && !Straining)
			_face = _aside < (to ?? 0) ? 1 : -1;
		_foot = new Vector2(Px(h.MidX + _aside), Px(h.Y + h.H));
		if (Game.Mode is not (Mode.Tell or Mode.Dead))
			return;
		var bottom = Corner().Y + Game.Room.H * World.CellH * Tile;
		var floor = _foot.Y;
		while (Game.World.At(World.Cell(_foot.X), World.Cell(floor)) is not ('#' or '=' or 'X') && floor < bottom)
			floor = (World.Cell(floor) + 1) * Tile;
		_foot.Y = Game.Mode == Mode.Tell ? floor : Math.Min(floor, Px(_foot.Y + 450 * Game.ModeT * Game.ModeT));
	}

	double _wasX;

	// 鏡頭：規則的位置，加上被拖著走的那幾像素。只會超出房間幾像素，那裡補了一圈牆
	void Aim()
	{
		const int spare = 4;
		double w = World.CellW * Tile, h = World.CellH * Tile;
		var r = Game.Room;
		var (x, y) = (Game.CamX, Game.CamY + (OnEdge ? Under : 0));
		if (!_calm)
		{
			x = Math.Clamp(Game.CamX + _camX.At + _kick.At * _kickWay.X, r.X * w - spare, (r.X + r.W - 1) * w + spare);
			y = Math.Clamp(Game.CamY + _camY.At + _kick.At * _kickWay.Y, r.Y * h - spare, (r.Y + r.H - 1) * h + Under);
		}
		// 人和鏡頭各自進位會差 1 像素，跑穩了人反而在畫面上來回抖。兩個一樣快的時候，鏡頭照人的進位走
		var gap = Game.Hero.MidX + _aside - x;
		var level = Math.Abs(Game.Hero.Vx) >= 20 && Math.Abs(gap - _gap) < 0.1;
		_onScreen = !level ? _foot.X - Px(x) : Math.Abs(_onScreen - gap) < 1 ? _onScreen : Px(gap);
		_gap = gap;
		_shift = new Vector2(_foot.X - _onScreen - Px(Game.CamX), Px(y) - Px(Game.CamY));
	}

	double _gap; // 人離畫面左邊多遠
	float _onScreen; // 同一個距離，進位以後的

	// 掉進坑裡，站在下一間的第一排平台上：規則還算在這一間，平台在畫面外面。鏡頭往下露一點，才看得到踩著什麼
	const int Under = 14;
	bool OnEdge => Game.Mode == Mode.Play && Game.Hero.Ground && Game.Hero.Y + Game.Hero.H >= (Game.Room.Y + Game.Room.H) * World.CellH * Tile;

	Vector2 Cam() => new Vector2(Px(Game.CamX), Px(Game.CamY) + 1) + _shift;

	// 房間左上角的像素座標
	Vector2 Corner() => new(Game.Room.X * World.CellW * Tile, Game.Room.Y * World.CellH * Tile);

	// 每次都一樣的亂數，用在貼圖的變化
	public static double Noise(double x, double y) => Mathf.PosMod(Math.Sin(x * 127.1 + y * 311.7) * 43758.5453, 1);

	int Frame(double speed = 8) => (int)(_t * speed);

	// ---- 粒子 ----

	public void AddBits()
	{
		foreach (var f in Game.Fx)
			switch (f.Kind)
			{
				case FxKind.Dust:
					Spray(5, f.X, f.Y - 1, 35, 0.35, 2, DustTone, 0, 12);
					break;
				case FxKind.Steam:
					Spray(2, f.X, f.Y, 24, 0.45, 3, SteamLit, -40);
					Spray(3, f.X, f.Y, 30, 0.35, 2, SteamDim, -40);
					break;
				case FxKind.Spark:
					Spray(9, f.X, f.Y, 170, 0.28, 2, Glow);
					break;
				case FxKind.Burst:
					Spray(10, f.X, f.Y, 150, 0.6, 3, Rust, 420, 40);
					Spray(5, f.X, f.Y, 90, 0.5, 2, RustLit, 420, 40);
					break;
				case FxKind.Splash:
					Spray(9, f.X, f.Y, 90, 0.45, 2, AcidTone, 420, 70);
					break;
				case FxKind.Charge:
					Spray(16, f.X, f.Y, 70, 0.7, 2, Glow, -80);
					break;
			}
		Game.Fx.Clear();
	}

	static readonly Color DustTone = new("#b3a78c"), SteamLit = new("#e2d8c4"), SteamDim = new("#a89c8a"), AcidTone = new("#e6e48e"), DripTone = new("#95c0cf");

	void Spray(int n, double x, double y, double speed, double life, double size, Color color, double pull = 300, double up = 0)
	{
		for (var i = 0; i < n; i++)
		{
			var v = Vector2.FromAngle((float)(GD.Randf() * Math.Tau)) * (float)speed * (float)GD.RandRange(0.4, 1.0);
			_bits.Add(new Bit { X = x, Y = y, Vx = v.X, Vy = v.Y - up, T = life * GD.RandRange(0.6, 1.0), Life = life, Size = size, Color = color, Pull = pull });
		}
	}

	internal void MoveBits(double dt)
	{
		if (GD.Randf() < dt * 5) // 天花板滴水
			Spray(1, Game.CamX + GD.Randf() * W, Game.CamY + GD.Randf() * 90, 1, 1.4, 1, DripTone, 380);
		foreach (var b in _bits)
		{
			b.T -= dt;
			b.Vy += b.Pull * dt;
			b.X += b.Vx * dt;
			b.Y += b.Vy * dt;
		}
		_bits.RemoveAll(b => b.T <= 0);
	}

	// ---- 光 ----

	const int MaxLamps = 64; // 跟 light.gdshader 的 MAX 一樣
	static readonly StringName LampsKey = "lamps", LampCountKey = "lamp_count", FiresKey = "fires", FireCountKey = "fire_count", BeamKey = "beam", ShadeKey = "shade", TiltKey = "tilt";
	static readonly Dictionary<string, Color> Shades = new()
	{
		["plant"] = new Color("#14171a", 0.36f),
		["dorm"] = new Color("#17110e", 0.36f),
		["vein"] = new Color("#0f1218", 0.42f),
		["still"] = new Color("#15130d", 0.36f),
		["deep"] = new Color("#1a2322", 0.3f),
	};
	readonly Vector4[] _lamps = new Vector4[MaxLamps], _fires = new Vector4[MaxLamps];
	int _lampCount, _fireCount;
	double _glow = 150; // 燈現在照多遠，慢慢變到 LampSize

	bool IsWorking() => !Straining && Still > 0.4 && Array.IndexOf(Work, Game.Near) >= 0 && !Game.Hero.Covered && !IsDark();

	bool IsDark()
	{
		if (Game.Hero.Out && !(Game.Pages == Story.Flee.Found && Game.Page > 2))
			return true;
		return Game.Day?.State == DayState.Dark || Game.Day?.State == DayState.Hang && Game.Hero.Covered;
	}

	// 聽到有人敲回來，燈會亮很多；阿讓問完那句話，又暗了一格
	double LampSize()
	{
		if (IsDark())
			return 30;
		if (Game.Day != null)
			return 190;
		if (Game.Flee != null)
			return 150 * Game.Power;
		if (Game.Mode == Mode.Tell && Game.Pages == Story.Meet)
			return Game.Page < 6 ? 190 : 125;
		return Game.Taken.Contains("met") ? 125 : Game.Taken.Contains("knock") ? 190 : 150;
	}

	void AddLamp(double x, double y, double r, double a = 1)
	{
		var cam = Cam();
		x -= cam.X;
		y -= cam.Y;
		if (x > -r && y > -r && x < W + r && y < H + r && _lampCount < MaxLamps)
			_lamps[_lampCount++] = new Vector4((float)x, (float)y, (float)r, (float)a);
	}

	void AddFire(double x, double y, float r, float a)
	{
		var cam = Cam();
		if (_fireCount < MaxLamps)
			_fires[_fireCount++] = new Vector4((float)(x - cam.X), (float)(y - cam.Y), r, a);
	}

	static readonly int[] LostGlow = [22, 24, 27, 30, 30, 27, 24, 22]; // 留在地上的電，跟著圖一起亮

	void SetLight()
	{
		_lampCount = _fireCount = 0;
		var beam = LightHero();
		foreach (var m in Game.World.Markers)
			if (m.Room == Game.Room)
				LightMarker(m);
		foreach (var f in Game.Foes)
			AddLamp(f.MidX, f.MidY, 48, 0.95);
		foreach (var s in Game.Shots)
			AddLamp(s.MidX, s.MidY, 36, 0.8);
		foreach (var d in Game.Drops)
			AddLamp(d.MidX, d.MidY, 36, 0.8);
		if (Game.Lost is { } lost)
			AddLamp(lost.X + 5, lost.Y + 9, LostGlow[Frame(4) % 8]);
		if (Game.Boss != null)
			AddLamp(Game.Boss.MidX, Game.Boss.MidY, 130);
		if (Game.Room.Id == "bottom")
			AddLamp(Corner().X + 31 * Tile, Corner().Y + 12 * Tile, 120, 0.8);
		if (Game.Pump is { } pump)
		{
			AddLamp(pump.MidX, pump.MidY, 110, 0.9);
			if (Game.World.Flow)
				AddLamp(pump.X, pump.Y + 18, 46);
		}
		if (Game.Brush != null)
			AddLamp(Game.Brush.MidX, Game.Brush.MidY, 80, 0.8);
		if (Game.Roll != null)
		{
			AddLamp(Game.Roll.X, Game.Roll.Y + 10, 70);
			AddLamp(Game.Roll.X, Game.Roll.Y + 90, 90, 0.7);
		}
		_light.SetShaderParameter(LampCountKey, _lampCount);
		_light.SetShaderParameter(FireCountKey, _fireCount);
		_light.SetShaderParameter(LampsKey, _lamps);
		_light.SetShaderParameter(FiresKey, _fires);
		_light.SetShaderParameter(BeamKey, beam);
		_light.SetShaderParameter(TiltKey, 0.05 + Math.Clamp(_packY.At, -3, 3) * 0.045); // 光束跟著頭上下甩
		_light.SetShaderParameter(ShadeKey, Shades[Game.Room.Look]);
	}

	// 主角自己的光，回傳探照燈的光束。光比身體慢一點，所以跟著背囊那根彈簧走
	Vector4 LightHero()
	{
		var h = Game.Hero;
		if (Game.Mode == Mode.Dead) // 只剩腰上的燈
		{
			AddLamp(_foot.X - 9 * _face, _foot.Y - 5, Math.Max(40, 150 - Game.ModeT * 300));
			return Vector4.Zero;
		}
		var hung = Game.Day?.State == DayState.Hang;
		var lift = hung ? 4 : IsWorking() ? -5 : -10; // 光從頭盔上的探照燈來，掛上鉤子以後從提燈來
		if (IsWorking())
			AddLamp(_foot.X + _face * 34, _foot.Y - 14, 60, 0.7);
		var at = hung ? new Vector2((float)h.MidX, (float)(h.Y + lift))
			: new Vector2(_foot.X + _face * 5 + _body.Bend(3) + Px(_packX.At), _foot.Y - (float)h.H + lift - _body.Tall + Px(_packY.At));
		AddLamp(at.X, at.Y, Mathf.Lerp(46, _glow + Math.Sin(_t * 7) * 2, _open), Mathf.Lerp(0.75, 1, _open));
		if (_open == 0 || IsDark())
			return Vector4.Zero;
		AddFire(at.X, at.Y, 95, 0.05f * (float)_open);
		var cam = Cam();
		return hung ? Vector4.Zero : new Vector4(at.X + _face * 2 - cam.X, at.Y - cam.Y, _face, (float)(_open * _beam));
	}

	void LightMarker(Marker m)
	{
		var x = m.Tx * Tile + 8;
		var y = m.Ty * Tile + 8;
		switch (m.Ch)
		{
			case 'L':
				AddLamp(x, y, 92 + Math.Sin(_t * 3 + m.Tx) * 3, 0.85);
				AddFire(x, y, 58, 0.24f);
				break;
			case 'S' or 'V':
				AddLamp(x, y - 14, 90);
				break;
			case 'N' or 'W':
				AddLamp(x, y - 14, 44, 0.8);
				break;
			case 'R':
				AddLamp(x, y - 22, 34, 0.55);
				break;
			case 'T' or 'P':
				AddLamp(x, y - 8, 50, 0.8);
				break;
			case 'q':
				AddLamp(x, y, 130);
				AddFire(x, y, 60, 0.35f);
				break;
			case 'y':
				AddLamp(x, y - 10, 60, 0.8);
				break;
			case 'A':
				AddLamp(x, y - 8, Game.Taken.Contains("wall") ? 80 : 30, 0.8);
				break;
			case 'D' or 'H' or 'C':
				if (!Game.Taken.Contains(m.Id))
					AddLamp(x, y, 64);
				break;
		}
	}
}
