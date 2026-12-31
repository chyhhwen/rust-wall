using System;
using System.Collections.Generic;
using System.Linq;
// 宿舍到死水段的機器：點名機、大刷、二號幫浦。

public partial class Game
{
	// ---- 點名機 ----
	// 掛在天花板的軌道上，只看得到「會動的光」。遮住燈，或亮著但站著不動，牠就找不到你。
	// 遮著燈按鈴，牠才會當成本人；聽到「到」牠會過去看，所以按完要趕快離開。

	public List<Marker> Beds() => World.Markers.FindAll(m => m.Ch == 'R');

	bool AllAnswered() => Beds().Take(6).All(m => Taken.Contains(m.Id));

	void RingBell(Marker m)
	{
		if (Roll == null || Taken.Contains(m.Id))
			return;
		var up = Pressed(Keys.Up);
		var n = Beds().IndexOf(m);
		if (n == 6)
		{
			if (Taken.Contains("voice"))
				Near = "第七張床　鈴鏽死了";
			else
			{
				Near = "按鈴";
				if (up)
				{
					Sounds.Add("clank");
					Say("第七張床的鈴鏽死了。");
				}
			}
			return;
		}
		Near = "替他答「到」";
		if (!up)
			return;
		// 亮著燈去按，牠看得出來你不是本人
		if (!Hero.Covered)
		{
			Say(string.Format(Story.Roll.Fake, "一二三四五六"[n]), 2.4);
			Sounds.Add("wind");
			if (Roll.State is not (RollState.Drop or RollState.Lift))
				RollListen(m);
			return;
		}
		Taken.Add(m.Id);
		SaveNow = true;
		Sounds.Add("bell");
		Say(Story.Roll.Here[n], 1.8);
		if (AllAnswered())
		{
			Roll.State = RollState.Ask;
			Roll.Goal = Beds()[6].Tx * Tile + 8;
		}
		else
			RollListen(m);
	}

	void RollListen(Marker m)
	{
		RollTo(RollState.Listen);
		Roll.Goal = m.Tx * Tile + 8;
	}

	void RollTo(RollState state, double t = 0)
	{
		Roll.State = state;
		Roll.T = t;
	}

	// 沿著軌道往 to 走，到了回傳 true
	bool RollGo(double to, double speed, double dt)
	{
		var b = Roll;
		var left = (Room.X * CellW + 4) * Tile;
		var right = ((Room.X + Room.W) * CellW - 4) * Tile;
		b.Vx = MoveToward(b.Vx, Math.Abs(to - b.X) < 3 ? 0 : Math.Sign(to - b.X) * speed, 900 * dt);
		b.X = Math.Max(left, Math.Min(right, b.X + b.Vx * dt));
		return Math.Abs(to - b.X) < 6;
	}

	void UpdateRoll(double dt)
	{
		var h = Hero;
		var b = Roll;
		var dx = h.MidX - b.X;
		var spotted = !h.Covered && (Math.Abs(h.Vx) > 15 || !h.Ground) && Math.Abs(dx) < 165;
		b.T -= dt;

		if (b.State == RollState.Ask)
		{
			b.Claw = Math.Max(0, b.Claw - 260 * dt);
			if (!RollGo(b.Goal, 110, dt))
				return;
			if (Taken.Add("voice"))
				SaveNow = true;
			if (Msg == null)
				Say(Story.Roll.Ask, 1);
			if (Math.Abs(dx) < 200)
				Near = "{voice}　放出燈裡的話";
			if (Pressed(Keys.Voice))
				Answer();
			return;
		}
		if (b.State is RollState.Drop or RollState.Lift)
		{
			b.Vx = 0;
			var ground = (Room.Y * CellH + 15) * Tile - b.Y - 22;
			if (b.State == RollState.Drop && b.T <= 0)
			{
				b.Claw = Math.Min(ground, b.Claw + 700 * dt);
				if (h.Overlaps(new Box { X = b.X - 13, Y = b.Y + b.Claw - 4, W = 26, H = 26 }) && h.DashT == 0 && h.SafeT == 0)
				{
					Grab();
					return;
				}
				if (b.Claw == ground)
				{
					Sounds.Add("clank");
					RollTo(RollState.Lift);
				}
			}
			if (b.State == RollState.Lift)
			{
				b.Claw = Math.Max(0, b.Claw - 260 * dt);
				if (b.Claw == 0)
					RollTo(RollState.Look, 0.7);
			}
			return;
		}
		if (spotted && b.State != RollState.Chase)
		{
			RollTo(RollState.Chase, 0.8);
			Sounds.Add("wind");
		}
		switch (b.State)
		{
			case RollState.Patrol:
				var end = b.Dir > 0 ? ((Room.X + Room.W) * CellW - 4) * Tile : (Room.X * CellW + 4) * Tile;
				if (RollGo(end, 45, dt))
					b.Dir = -b.Dir;
				break;
			case RollState.Listen:
				if (RollGo(b.Goal, 190, dt))
					RollTo(RollState.Drop, 0.5);
				break;
			case RollState.Look:
				b.Vx = 0;
				if (b.T <= 0)
					RollTo(RollState.Patrol);
				break;
			case RollState.Chase:
				// 爪子掉下來要時間，所以瞄準你等一下會到的地方
				if (spotted)
				{
					b.T = 0.8;
					b.Goal = h.MidX + h.Vx * 0.35;
				}
				if (RollGo(b.Goal, 210, dt))
					RollTo(RollState.Drop, 0.15);
				else if (b.T <= 0)
					RollTo(RollState.Look, 0.7);
				break;
		}
	}

	// 抓到就扣一格電，放回最近的床
	void Grab()
	{
		var h = Hero;
		var bed = Beds().MinBy(m => Math.Abs(m.Tx * Tile - h.X));
		HurtHero(h.MidX);
		RollTo(RollState.Lift);
		if (Mode != Mode.Play)
			return;
		h.X = bed.Tx * Tile + 3;
		h.Y = (bed.Ty + 1) * Tile - h.H;
		h.Vx = h.Vy = 0;
		h.StunT = 0.5;
		h.SafeT = 2;
		Fade = 1;
		Say(Story.Roll.Grab, 1.8);
	}

	void Answer()
	{
		Roll = null;
		Taken.Add("roll");
		SaveNow = true;
		SetDoors();
		Sounds.Add("save");
		Tell(Scene.Talk, [.. Story.Roll.Answer, Story.Roll.Slip]);
	}

	// ---- 水脈：敲管子、大刷 ----

	void Knock(Marker m)
	{
		if (Echo > 0)
			return;
		Sounds.Add("knock");
		Puff(FxKind.Dust, m.Tx * Tile + 8, m.Ty * Tile - 6);
		Echo = Brush != null ? 3.2 : 1.9; // 過一會兒，阿讓會敲回來
		if (Brush != null && Brush.State != BrushState.Stuck)
			Brush.Next = 1;
	}

	void HearEcho()
	{
		Sounds.Add("echo");
		if (Room.Id == "tap" && Taken.Add("knock"))
		{
			SaveNow = true;
			SetDoors();
			Shake = 0.6;
			for (var x = 7; x < 11; x++)
				Puff(FxKind.Burst, (Room.X * CellW + x) * Tile + 8, (Room.Y * CellH + 15) * Tile + 8);
			Say(Story.Tap.Reply, 5);
		}
		if (Brush != null && Brush.State != BrushState.Stuck)
			Brush.Next = -1;
	}

	public const int WallHits = 5; // 牆要撞幾次才會破

	// 大刷只認聲音：右邊有人敲管子就往右衝，左邊阿讓一回，牠就掉頭往左衝。
	// 助跑夠遠才撞得裂那面牆，所以要先把牠引到右邊去。
	void UpdateBrush(double dt)
	{
		var h = Hero;
		var b = Brush;
		b.T -= dt;
		switch (b.State)
		{
			case BrushState.Stuck:
				return;
			case BrushState.Scrub:
				if (!b.Told && h.X < (Room.X * CellW + 56) * Tile)
				{
					b.Told = true;
					World.Shut.Add('G');
					Sounds.Add("gate");
					Say(Story.Brush.Enter, 4);
				}
				b.Vx = 0;
				if (b.Next != 0)
				{
					b.Dir = b.Next;
					b.Next = 0;
					b.State = BrushState.Wind;
					b.T = 0.55;
					Sounds.Add("wind");
				}
				break;
			case BrushState.Wind:
				if (b.T <= 0)
				{
					b.State = BrushState.Charge;
					b.From = b.X;
				}
				break;
			case BrushState.Charge:
				b.Vx = MoveToward(b.Vx, b.Dir * (225.0 + b.Hits * 20), 420 * dt);
				var hit = MoveBox(b, b.Vx * dt, 0);
				if (Math.Floor(b.X / 14) != Math.Floor((b.X - b.Vx * dt) / 14))
					Puff(FxKind.Dust, b.Dir > 0 ? b.X : b.X + b.W, b.Y + b.H);
				if (hit.Wall != null)
				{
					Shake = 0.8;
					Sounds.Add("gate");
					b.Vx = 0;
					b.State = BrushState.Dazed;
					b.T = 1;
					ShakeLoose(4 + b.Hits);
					if (b.Dir < 0 && Math.Abs(b.From - b.X) > 200)
					{
						for (var i = 0; i < 4; i++)
							Puff(FxKind.Burst, (Room.X * CellW + 9) * Tile - 4, b.Y + i * 11);
						b.Hits++;
						if (b.Hits == WallHits)
						{
							BreakOut();
							return;
						}
						Say(Story.Brush.Crack[b.Hits - 1], 2.4);
					}
				}
				break;
			case BrushState.Dazed:
				if (b.T <= 0)
					b.State = BrushState.Scrub;
				break;
		}
		if (h.Overlaps(new Box { X = b.X + 4, Y = b.Y + 5, W = b.W - 8, H = b.H - 5 }))
			HurtHero(b.MidX);
	}

	// 撞到牆會震下幾塊鏽，中間那塊對準你，站著不動會被砸到
	void ShakeLoose(int n)
	{
		var top = (Room.Y * CellH + 4) * Tile + 2;
		for (var i = 0; i < n; i++)
		{
			var x = Hero.MidX + (i - n / 2) * 34;
			if (World.At(World.Cell(x), World.Cell(top)) == '.')
				Shots.Add(new Shot { Kind = ShotKind.Drop, X = x - 4, Y = top, W = 8, H = 8, G = 230, T = 5 });
		}
	}

	void BreakOut()
	{
		Taken.Add("wall");
		SaveNow = true;
		SetDoors();
		World.Shut.Remove('G');
		Brush.State = BrushState.Stuck;
		Shake = 1;
		Sounds.Add("break");
		Say(Story.Brush.Down, 5);
	}

	void Meet()
	{
		Taken.Add("met");
		SetDoors();
		SaveNow = true;
		Hero.Vx = 0;
		Act = 3;
		Tell(Scene.Talk, Story.Meet, Mode.End);
	}

	// ---- 死水段：水和二號幫浦 ----

	public const int ClockHits = 7; // 鐘要撞幾次才會掉

	void UpdateTide(double dt)
	{
		if (Room.Look != "still")
			return;
		var was = World.Flow;
		Tide += dt;
		World.Flow = Taken.Contains("pump") || Tide % TideSecs < FlowSecs;
		if (was == World.Flow)
			return;
		Sounds.Add(was ? "stop" : "water");
		if (!was)
			return;
		if (Pump != null)
			Say(Story.Pump.Off, 1.4);
		else if (!Heard)
		{
			Heard = true;
			Say(Story.Pump.Far, 4);
		}
	}

	// 敲牠的殼，牠以為有人來上班，會馬上再轉一輪
	void WakePump()
	{
		Sounds.Add("clank");
		Puff(FxKind.Spark, Hero.MidX + Hero.Face * 18, Hero.MidY);
		if (World.Flow || Taken.Contains("pump"))
			return;
		Tide = 0;
		Pump.JetT = 0.38;
		Say(Story.Pump.Wake, 1.6);
	}

	void UpdatePump(double dt)
	{
		var h = Hero;
		var p = Pump;
		foreach (var j in Jets)
		{
			j.T += dt;
			if (j.T > 0.6 && j.T < 1.1 && h.Overlaps(new Box { X = j.X - 9, Y = p.Y + p.H - 62, W = 18, H = 62 }))
				HurtHero(j.X);
		}
		Jets.RemoveAll(j => j.T >= 1.1);
		if (Taken.Contains("pump"))
			return;
		if (!World.Flow)
		{
			p.Guard = false;
			return;
		}

		// 轉的時候會從地上噴蒸汽：一道在你快走到的地方，一道守著鐘前面
		p.JetT -= dt;
		if (p.JetT <= 0)
		{
			p.JetT = 0.8 - p.Hits * 0.04;
			Jets.Add(new Jet { X = h.MidX + h.Vx * 0.6 });
			Jets.Add(new Jet { X = p.X - 26 - Rand() * 60 });
			Sounds.Add("hiss");
		}
		// 鏽掉光時鐘才露出來，要用衝刺撞，一輪只撞得到一次
		if (p.Guard || h.DashT == 0 || !h.Overlaps(new Box { X = p.X - 7, Y = p.Y + 8, W = 18, H = 20 }))
			return;
		p.Guard = true;
		p.Hits++;
		h.DashT = 0;
		h.Vx = -h.Face * 190;
		h.Vy = -150;
		h.StunT = 0.2;
		h.SafeT = 0.9;
		h.Ground = false;
		StopT = 0.07;
		Shake = 0.7;
		Puff(FxKind.Burst, p.X, p.Y + 18);
		Sounds.Add("break");
		if (p.Hits < ClockHits)
		{
			Say(Story.Pump.Hit[p.Hits * 2 / ClockHits], 1.8);
			Tide = FlowSecs - 0.35;
			return;
		}
		Taken.Add("pump");
		SaveNow = true;
		Jets.Clear();
		SetDoors();
		Shake = 1;
		Say(Story.Pump.Done, 5);
	}
}
