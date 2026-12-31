using System;
using System.Collections.Generic;
using System.Linq;
// 遊戲規則。這裡不碰畫面、聲音和鍵盤，所以可以不開視窗直接測。
// 單位：像素和秒。X、Y 都是左上角。

public partial class Game
{
	public const int BossHp = 28;
	const double Tile = World.Tile;
	const int CellW = World.CellW, CellH = World.CellH;
	const double Eps = 0.001;

	// 死水段的水：流 4.5 秒、停 3.5 秒，一直輪流
	public const double TideSecs = 8, FlowSecs = 4.5;

	public readonly World World = new();
	public Mode Mode;
	public double ModeT;
	public readonly Hero Hero = new();
	public Room Room;
	public readonly List<Foe> Foes = [];
	public readonly List<Shot> Shots = [];
	public readonly List<Drop> Drops = [];
	public readonly List<Jet> Jets = [];
	// 這幾個沒有的時候是 null
	public Boss Boss;
	public Roll Roll;
	public Brush Brush;
	public Pump Pump;
	public Valve Valve;
	public Flee Flee;
	public Day Day;
	public Msg Msg;
	public Spot Respawn; // 還沒休息過是 null
	public double Echo, Tide;
	public Ending Ending;
	public double Power = 1;
	public readonly HashSet<(int X, int Y)> Seen = []; // 走過的畫面
	public readonly HashSet<string> Taken = [];
	public readonly List<(int X, int Y)> Broken = [];
	public bool BossDead, Done, DoorOpen, Heard;
	public int Act = 1, Deaths;
	public double Time;
	public Spot Safe;
	public Keys Prev;
	public double StopT, Shake, Fade = 1;
	public string Near = "";
	public char Got; // 剛撿到的東西，用地圖上的字：D j C H
	public double CamX, CamY;
	public long Rng = 7;
	public Scene Scene;
	public string[][] Pages = [];
	public int Page;
	Action _then;
	public readonly List<Fx> Fx = [];
	public readonly List<string> Sounds = [];
	public bool SaveNow;

	Keys _held, _pressed; // 這一格按著的、剛按下去的

	bool Held(Keys k) => (_held & k) != 0;

	bool Pressed(Keys k) => (_pressed & k) != 0;

	// ---- 一局遊戲 ----

	public Game(Save save = null)
	{
		if (save != null)
		{
			Seen.UnionWith(save.Seen.Select(s => s.Split(',')).Select(s => (int.Parse(s[0]), int.Parse(s[1]))));
			Taken.UnionWith(save.Taken);
			Broken.AddRange(save.Broken.Select(b => ((int)b[0], (int)b[1])));
			BossDead = save.BossDead;
			Done = save.Done;
			Time = save.Time;
			Deaths = (int)save.Deaths;
			if (save.Respawn is { X: > 0 }) // 還沒休息過的，存檔裡是 {}
				Respawn = save.Respawn;
			Hero.HasDash = save.HasDash;
			Hero.HasShade = save.HasShade;
			Hero.HasBoost = save.HasBoost;
			Hero.Hp = Hero.MaxHp = (int)save.MaxHp;
			Lost = save.Lost;
		}
		foreach (var b in Broken)
			foreach (var c in World.RustCluster(b.X, b.Y))
				World.Grid[c.Y, c.X] = '.';
		var start = Start();
		Hero.X = Respawn?.X ?? start.Tx * Tile + 3;
		Hero.Y = Respawn?.Y ?? start.Ty * Tile - 2;
		Hero.Vy = Respawn?.Vy ?? 0; // 逃水時從下面跳上來的，重開也要有往上的力
		_stood = Safe = new Spot { X = Hero.X, Y = Hero.Y };
		EnterRoom(World.RoomAt(Hero.MidX, Hero.MidY));
		if (save?.Day > 10)
			Day = NewDay(11);
		else if (save?.Day > 0 || Taken.Contains("found")) // 門開了、天數還是 0，是舊版存在兩段中間的
			StartDay(Math.Max((int)save.Day, 1));
		if (save == null)
			Tell(Scene.Intro, Story.Intro);
	}

	Marker Start() => World.Markers.Find(m => m.Ch == '@');

	public Save SaveData() => new()
	{
		Respawn = Respawn ?? new Spot(),
		Seen = [.. Seen.Select(c => $"{c.X},{c.Y}")],
		Taken = [.. Taken],
		Broken = [.. Broken.Select(b => new double[] { b.X, b.Y })],
		BossDead = BossDead,
		Done = Done,
		Time = Time,
		Deaths = Deaths,
		HasDash = Hero.HasDash,
		HasShade = Hero.HasShade,
		HasBoost = Hero.HasBoost,
		MaxHp = Hero.MaxHp,
		Lost = Lost,
		Day = Day?.N ?? 0,
	};

	// 每次結果都一樣的亂數，測試才能重播
	double Rand()
	{
		Rng = Rng * 16807 % 2147483647;
		return Rng / 2147483647.0;
	}

	static double MoveToward(double from, double to, double step) =>
		Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;

	// 一頁一頁講故事，講完做 then。scene 決定畫什麼背景
	void Tell(Scene scene, string[][] text, Action then)
	{
		Go(Mode.Tell);
		Scene = scene;
		Pages = text;
		Page = 0;
		_then = then;
	}

	void Tell(Scene scene, string[][] text, Mode next = Mode.Play) => Tell(scene, text, () => Go(next));

	void Go(Mode next)
	{
		Mode = next;
		ModeT = 0;
	}

	public void Say(string text, double t = 3) => Msg = new Msg { Text = text, T = t };

	void EnterRoom(Room next)
	{
		StartFlee(next);
		Room = next;
		Foes.Clear();
		Shots.Clear();
		Drops.Clear();
		Jets.Clear();
		Boss = null;
		Roll = null;
		Brush = null;
		Pump = null;
		Valve = null;
		Echo = 0;
		World.Level = 0;
		World.Shut.Remove('G');
		SetDoors();
		Fade = 1;
		foreach (var m in World.Markers)
		{
			if (m.Room != Room || Day != null) // 流十天的時候，水廠裡沒有蟲了
				continue;
			var foot = (m.Ty + 1) * Tile;
			var cx = m.Tx * Tile + Tile / 2;
			switch (m.Ch)
			{
				case 'c':
					Foes.Add(new Foe { Kind = FoeKind.Crawler, X = cx - 7, Y = foot - 11, W = 14, H = 11, Vx = -28, Hp = 2 });
					break;
				case 'm':
					Foes.Add(new Foe { Kind = FoeKind.Moth, X = cx - 6, Y = foot - 13, W = 12, H = 10, Hx = cx - 6, Hy = foot - 13, Hp = 2, T = m.Tx });
					break;
				case 't':
					Foes.Add(new Foe { Kind = FoeKind.Turret, X = cx - 7, Y = foot - 15, W = 14, H = 15, Hp = 3, T = 1 });
					break;
				case 'B':
					if (!BossDead)
						Boss = new Boss { Kind = FoeKind.Boss, X = cx - 26, Y = foot - 44, W = 52, H = 44, Hp = BossHp };
					break;
			}
		}
		if (Room.Id == "beds" && !Taken.Contains("roll"))
		{
			Roll = new Roll { X = (Room.X * CellW + 60) * Tile, Y = (Room.Y * CellH + 5) * Tile };
			if (AllAnswered())
			{
				Roll.State = RollState.Ask;
				Roll.Goal = Beds()[6].Tx * Tile + 8;
			}
		}
		if (Room.Id == "brush")
			Brush = new Brush { X = (Room.X * CellW + 12) * Tile, Y = (Room.Y * CellH + 15) * Tile - 36, W = 46, H = 36, State = Taken.Contains("wall") ? BrushState.Stuck : BrushState.Scrub };
		if (Room.Id == "pump")
			Pump = new Pump { X = (Room.X * CellW + 40) * Tile, Y = (Room.Y * CellH + 15) * Tile - 74, W = 70, H = 74 };
		if (Room.Id == "bottom" && !Taken.Contains("valve"))
			Valve = new Valve { State = GatesOpen() < 3 ? ValveState.Pull : ValveState.Look };
		if (Room.Id == "spill" && Taken.Add("act4"))
		{
			SaveNow = true;
			Act = 4;
			Tell(Scene.Spill, Story.Spill, Mode.End);
		}
		if (Room.Id == "descent" && Taken.Add("act2"))
		{
			SaveNow = true;
			Act = 2;
			Tell(Scene.Descent, Story.Descent, Mode.End);
		}
		MoveCamera(1);
	}

	// 鐵門：總閥打開後才開，拉下拉桿就關上，之後敲門會再開到離開這兩個房間為止。
	// Taken 除了撿到的東西，也記做過的事：lever 拉過桿、roll 點完名、act2 走完第二段、voice 會放錄音、
	// knock 敲過管子、wall 大刷撞破牆、met 遇到阿讓、
	// pump 撞爛二號幫浦的鐘、act4 走完第四段、
	// valve 放開深閥、boost 拿到第二組推進器、act5 走完第五段、
	// flee 開始逃水、out 燈滅了、found 門開了。
	void SetDoors()
	{
		if (Room.Id != "core" && Room.Id != "door")
			DoorOpen = false;
		SetShut('K', !(Done && (!Taken.Contains("lever") || DoorOpen || Taken.Contains("found"))));
		World.Flood = !Taken.Contains("lever");
		World.Clean = Taken.Contains("pump");
		SetShut('Y', !Taken.Contains("roll"));
		SetShut('U', !Taken.Contains("knock"));
		SetShut('Z', !Taken.Contains("wall"));
		SetShut('J', !Taken.Contains("met"));
		SetShut('I', !Taken.Contains("pump"));
		SetShut('M', !Taken.Contains("boost"));
		SetShut('u', !Taken.Contains("act5"));
	}

	void SetShut(char ch, bool closed)
	{
		if (closed)
			World.Shut.Add(ch);
		else
			World.Shut.Remove(ch);
	}

	void MoveCamera(double k)
	{
		const double w = CellW * Tile, h = CellH * Tile;
		var x = Math.Max(Room.X * w, Math.Min((Room.X + Room.W - 1) * w, Hero.MidX + Hero.Face * 28 - w / 2));
		var y = Math.Max(Room.Y * h, Math.Min((Room.Y + Room.H - 1) * h, Hero.MidY - h / 2));
		CamX += (x - CamX) * k;
		CamY += (y - CamY) * k;
	}

	public void Update(Keys held, double dt)
	{
		_held = held;
		_pressed = held & ~Prev;
		Prev = held;
		ModeT += dt;
		Fade = Math.Max(0, Fade - dt * 3.5);
		Shake = Math.Max(0, Shake - dt * 2.5);
		if (Msg != null)
		{
			Msg.T -= dt;
			if (Msg.T <= 0)
				Msg = null;
		}

		switch (Mode)
		{
			case Mode.Map:
			case Mode.Pause:
				if (Pressed(Keys.Map | Keys.Pause) || (Mode == Mode.Pause && Pressed(Keys.Jump)))
					Go(Mode.Play);
				return;
			case Mode.Tell:
				if (ModeT > 0.3 && Pressed(Keys.Jump | Keys.Attack | Keys.Dash | Keys.Up))
				{
					ModeT = 0;
					if (Pages == Story.Flee.Voice && Page == 3)
						Sounds.Add("knock"); // 門外敲回來
					Page++;
					if (Page >= Pages.Length)
					{
						Go(Mode.Play);
						_then();
					}
				}
				return;
			case Mode.Got:
			case Mode.End:
				if (ModeT > 0.8 && Pressed(Keys.Jump | Keys.Attack | Keys.Dash))
				{
					if (Mode == Mode.End && Act == 1)
						Say(Story.Door.Open, 5);
					Go(Mode.Play);
					if (Ending == Ending.Shut)
						StartDay(Day.N); // 關上以後，可以回到那一天重來
					Ending = Ending.None;
				}
				return;
			case Mode.Dead:
				if (ModeT > 1.3)
					Revive();
				return;
		}
		if (Pressed(Keys.Map))
		{
			Go(Mode.Map);
			return;
		}
		if (Pressed(Keys.Pause))
		{
			Go(Mode.Pause);
			return;
		}

		Time += dt;
		if (StopT > 0)
		{
			StopT -= dt;
			return;
		}
		if (Step(dt))
			MoveCamera(1 - Math.Pow(0.0005, dt));
	}

	// 走一格。回傳 false 表示中途開始講故事、倒下或換了模式，鏡頭先不動
	bool Step(double dt)
	{
		UpdateTide(dt);
		if (Flee != null)
			UpdateFlee(dt);
		if (Day != null && UpdateDay(dt))
			return true;
		if (Mode != Mode.Play)
			return false;
		if (Valve != null && UpdateValve(dt))
			return true;
		UpdateHero(dt);
		if (Mode != Mode.Play)
			return false;
		TouchCell();
		UpdateFoes(dt);
		if (Roll != null)
			UpdateRoll(dt);
		if (Echo > 0)
		{
			Echo -= dt;
			if (Echo <= 0)
				HearEcho();
		}
		if (Brush != null)
			UpdateBrush(dt);
		if (Pump != null)
			UpdatePump(dt);
		if (Boss != null)
			UpdateBoss(dt);
		UpdateShots(dt);
		return true;
	}
}
