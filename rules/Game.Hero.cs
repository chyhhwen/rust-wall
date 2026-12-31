using System;
using System.Collections.Generic;
using System.Linq;
// 主角：走、跳、衝刺、揮扳手、用東西、受傷。

public partial class Game
{
	// 移動時撞到了什麼
	struct Hit
	{
		public bool Up, Down;
		public (int X, int Y)? Wall;
	}

	// 走一格發生了什麼
	struct Moved
	{
		public bool Jumped, Landed, Dashed, Boosted;
		public (int X, int Y)? Rust;
	}

	// 會變硬的格子有三種：鏽蟲（燈照著就硬）、死水段的鏽（水停就硬）、井底的鏽（慢慢長起來）。
	// 變硬的時候剛好站在裡面的話，那幾格先不變硬，免得卡住。
	void FeelSoft(Hero h)
	{
		var soft = new List<int>();
		if ((h.WasCovered && !h.Covered) || (h.WasFlow && !World.Flow) || World.Level > h.WasLevel || h.Soft.Count > 0)
			for (var ty = World.Cell(h.Y); ty <= World.Cell(h.Y + h.H - Eps); ty++)
				for (var tx = World.Cell(h.X); tx <= World.Cell(h.X + h.W - Eps); tx++)
				{
					var id = World.Key(tx, ty);
					var (was, now) = World.At(tx, ty) switch
					{
						'%' => (h.WasCovered, h.Covered),
						'&' => (h.WasFlow, World.Flow),
						'*' => (h.WasLevel <= World.Order[id], World.Level <= World.Order[id]),
						_ => (false, true),
					};
					if (!now && (was || h.Soft.Contains(id)))
						soft.Add(id);
				}
		h.WasCovered = h.Covered;
		h.WasFlow = World.Flow;
		h.WasLevel = World.Level;
		h.Soft = soft;
		World.Dark = h.Covered;
		World.Soft = soft;
	}

	// 角色、敵人、頭目都用同一個移動函式
	Hit MoveBox(Box e, double dx, double dy, bool dropThrough = false)
	{
		var hit = new Hit();
		e.X += dx;
		if (dx != 0)
		{
			var tx = World.Cell(dx > 0 ? e.X + e.W - Eps : e.X);
			for (var ty = World.Cell(e.Y); ty <= World.Cell(e.Y + e.H - Eps); ty++)
			{
				if (!World.Solid(tx, ty))
					continue;
				e.X = dx > 0 ? tx * Tile - e.W : (tx + 1) * Tile;
				hit.Wall = (tx, ty);
			}
		}
		var feet = e.Y + e.H;
		e.Y += dy;
		if (dy != 0)
		{
			var ty = World.Cell(dy > 0 ? e.Y + e.H - Eps : e.Y);
			for (var tx = World.Cell(e.X); tx <= World.Cell(e.X + e.W - Eps); tx++)
			{
				var platform = dy > 0 && !dropThrough && World.At(tx, ty) == '=' && feet <= ty * Tile + 0.01;
				if (!World.Solid(tx, ty) && !platform)
					continue;
				e.Y = dy > 0 ? ty * Tile - e.H : (ty + 1) * Tile;
				if (dy > 0)
					hit.Down = true;
				else
					hit.Up = true;
			}
		}
		return hit;
	}

	// 只管走、跳、衝刺
	Moved MoveHero(Hero h, double dt)
	{
		var ev = new Moved();
		FeelSoft(h);
		h.Coyote = h.Ground ? Feel.Coyote : Math.Max(0, h.Coyote - dt);
		h.Buffer = Pressed(Keys.Jump) ? Feel.Buffer : Math.Max(0, h.Buffer - dt);
		h.DashCd = Math.Max(0, h.DashCd - dt);
		h.StunT = Math.Max(0, h.StunT - dt);
		h.BoostT = Math.Max(0, h.BoostT - dt);
		var dir = h.StunT > 0 ? 0 : (Held(Keys.Right) ? 1 : 0) - (Held(Keys.Left) ? 1 : 0);

		if (h.HasDash && !h.Out && Pressed(Keys.Dash) && h.DashCd == 0 && h.AirDash && h.StunT == 0)
		{
			if (dir != 0)
				h.Face = dir;
			if (h.HasBoost && Held(Keys.Up))
			{
				h.Vy = -Feel.Boost;
				h.BoostT = 0.4;
				h.Ground = false;
				ev.Boosted = true;
			}
			else
				h.DashT = Feel.DashTime;
			h.DashCd = Feel.DashTime + Feel.DashCooldown;
			h.AirDash = false;
			ev.Dashed = true;
		}
		if (h.DashT > 0)
		{
			h.DashT = Math.Max(0, h.DashT - dt);
			h.Vx = h.Face * Feel.DashSpeed;
			h.Vy = 0;
		}
		else
		{
			if (dir != 0 && h.AttackT == 0)
				h.Face = dir;
			if (h.StunT == 0)
			{
				var speed = h.Covered ? Feel.CoveredSpeed : Feel.Speed; // 摸黑走得比較慢
				var accel = Math.Abs(h.Vx) > speed ? 2400 : h.Ground ? Feel.Accel : Feel.AirAccel;
				h.Vx = MoveToward(h.Vx, dir * speed, accel * dt);
			}
			if (h.Buffer > 0 && h.Coyote > 0 && h.StunT == 0 && !Held(Keys.Down))
			{
				h.Vy = -Feel.Jump;
				h.Buffer = 0;
				h.Coyote = 0;
				h.Ground = false;
				ev.Jumped = true;
			}
			// 提早放開跳躍鍵，就跳得比較低
			var pull = h.Vy < 0 && !Held(Keys.Jump) && h.BoostT == 0 ? 2.2 : 1;
			h.Vy = Math.Min(Feel.Fall, h.Vy + Feel.Gravity * pull * dt);
		}

		var wasDash = h.DashT > 0 || (ev.Dashed && !ev.Boosted);
		var hit = MoveBox(h, h.Vx * dt, h.Vy * dt, Held(Keys.Down));
		if (hit.Wall is var (wx, wy))
		{
			if (wasDash && World.At(wx, wy) == 'X')
				ev.Rust = (wx, wy);
			h.Vx = 0;
			h.DashT = 0;
		}
		ev.Landed = hit.Down && !h.Ground;
		if (h.DashT == 0)
			h.Ground = hit.Down;
		if (hit.Down || hit.Up)
			h.Vy = 0;
		if (h.Ground)
			h.AirDash = true;
		return ev;
	}

	bool TouchesAcid(Box e)
	{
		var y = World.Cell(e.Y + e.H - 1);
		for (var x = World.Cell(e.X + 2); x <= World.Cell(e.X + e.W - 2); x++)
		{
			var ch = World.At(x, y);
			if (ch == '^' || (ch == 'F' && World.Flood) || (ch == '~' && !World.Clean))
				return true;
		}
		return false;
	}

	void UpdateHero(double dt)
	{
		var h = Hero;
		h.SafeT = Math.Max(0, h.SafeT - dt);
		h.AttackT = Math.Max(0, h.AttackT - dt);
		h.Swing = Math.Max(0, h.Swing - dt);

		h.Covered = h.HasShade && Held(Keys.Cover);
		var ev = MoveHero(h, dt);
		if (ev.Jumped)
		{
			Sounds.Add("jump");
			Puff(FxKind.Dust, h.MidX, h.Y + h.H);
		}
		if (ev.Landed)
			Puff(FxKind.Dust, h.MidX, h.Y + h.H);
		if (ev.Dashed)
			Sounds.Add("dash");
		if (ev.Boosted && Flee != null)
			Power = Math.Max(0.3, Power - 0.16); // 逃水的時候，噴一次燈就暗一點
		if (h.DashT > 0 || h.BoostT > 0.15)
			Puff(FxKind.Steam, h.MidX, h.MidY);
		if (ev.Rust is var (rx, ry))
			BreakRust(rx, ry);

		var next = World.RoomAt(h.MidX, h.MidY);
		if (next != null && next != Room)
		{
			// 從下面跳進上一層時多推一把，才不會又掉回去
			if (next.Y < Room.Y && h.Vy < 0)
				h.Vy = Math.Min(h.Vy, -250);
			EnterRoom(next);
			Safe = new Spot { X = h.X, Y = h.Y };
			if (Day?.N == 3)
			{
				EndShut(); // 第三天走開，別人就去關
				return;
			}
			if (next.Id == "door" && World.Flood)
				Say(Story.Door.Flood, 5);
		}
		Seen.Add(((int)Math.Floor(h.MidX / Tile / CellW), (int)Math.Floor(h.MidY / Tile / CellH)));
		if (Mode != Mode.Play)
			return;

		// 記住最後一塊站得穩的地，掉進酸水就回到這裡
		if (h.Ground && !NearAcid(h))
			_stood = Safe = new Spot { X = h.X, Y = h.Y };
		if (TouchesAcid(h))
		{
			Puff(FxKind.Splash, h.MidX, h.Y + h.H);
			HurtHero(h.MidX, true);
			if (Mode == Mode.Play)
			{
				h.X = Safe.X;
				h.Y = Safe.Y;
				h.WasCovered = h.WasFlow = true; // 送回來的地方可能在鏽裡面，當作剛變硬，那幾格先放過
				h.Vx = h.Vy = 0;
				h.StunT = 0.35;
				h.DashT = 0;
				Fade = 0.8;
			}
		}

		if (Pressed(Keys.Attack) && h.AttackT == 0 && h.DashT == 0 && h.StunT == 0)
		{
			h.AttackT = Feel.AttackTime + 0.06;
			h.Swing = Feel.AttackTime;
			h.Struck.Clear();
			Sounds.Add("swing");
		}
		if (h.Swing > Feel.AttackTime - 0.15)
			Strike();

		Near = "";
		if (Pressed(Keys.Voice) && Taken.Contains("voice") && Roll == null)
			PlayVoice();
		foreach (var m in World.Markers)
			if (Mode == Mode.Play && m.Room == Room && Math.Abs(m.Tx * Tile + 8 - h.MidX) <= 18 && Math.Abs(m.Ty * Tile + 8 - h.MidY) <= 20)
				Use(m, dt);
	}

	// 站在 m 旁邊時能做的事
	void Use(Marker m, double dt)
	{
		var h = Hero;
		var up = Pressed(Keys.Up);
		switch (m.Ch)
		{
			case 'D':
			case 'H':
			case 'C':
				PickUp(m);
				break;
			case 'S':
				Near = "休息並存檔";
				if (up && h.Ground)
					Rest(m);
				break;
			case 'N':
				Near = Taken.Contains(m.Id) ? "再看一次巡檢卡" : "看巡檢卡";
				if (up)
				{
					Taken.Add(m.Id);
					SaveNow = true;
					Tell(Scene.Card, [Story.Cards[m.Room.Id]]);
				}
				break;
			case 'V':
				if (BossDead && !Done)
				{
					Near = "轉開總閥";
					if (up)
						Finish();
				}
				if (Day?.N < 10)
					NearValve(dt);
				break;
			case 'h':
				if (Day?.N == 10)
				{
					Near = "把燈掛回鉤子";
					if (up)
						Hang(m);
				}
				break;
			case 'W':
				if (Flee == null && !(m.Room.Id == "door" && Taken.Contains("found")))
				{
					Near = "看一看";
					if (up)
						Tell(Scene.Talk, [Story.Looks[m.Room.Id]]);
				}
				break;
			case 'T':
				if (World.Flood)
				{
					Near = "拉下拉桿";
					if (up)
						PullLever();
				}
				break;
			case 'O':
				if (Flee != null)
				{
					Near = "敲門";
					if (up)
						KnockDoor();
				}
				else if (Done && World.Shut.Contains('K'))
				{
					Near = m.Room.Id == "door" ? "把燈貼在門上" : "叫老柵開門";
					if (up)
					{
						DoorOpen = true;
						SetDoors();
						Sounds.Add("gate");
						Say(Story.Door.Warm);
					}
				}
				break;
			case 'v':
				if (Valve?.State == ValveState.Swap)
				{
					Near = "按住，拉住拉桿";
					if (Held(Keys.Up) && h.Ground)
						HoldValve(m);
				}
				break;
			case 'j':
				if (Taken.Contains("valve"))
					PickUp(m);
				break;
			case '!':
				if (h.Ground && Taken.Add("act5"))
				{
					SaveNow = true;
					Act = 5;
					Tell(Scene.Rise, Story.Rise, Mode.End);
				}
				break;
			case 'P':
				Near = "敲管子";
				if (up)
					Knock(m);
				break;
			case 'A':
				if (Taken.Contains("wall") && !Taken.Contains("met"))
					Meet();
				break;
			case 'R':
				RingBell(m);
				break;
		}
	}

	void Puff(FxKind kind, double x, double y) => Fx.Add(new Fx { Kind = kind, X = x, Y = y });

	bool NearAcid(Box h)
	{
		var y = World.Cell(h.Y + h.H + 1);
		for (var x = World.Cell(h.X - 6); x <= World.Cell(h.X + h.W + 6); x++)
		{
			var ch = World.At(x, y);
			if (!World.Solid(x, y) && ch != '=')
				return true;
			if (ch is '%' or '&' or '*' or 'X') // 隨時會散開或被撞開，不算站得穩
				return true;
		}
		return false;
	}

	static Box SwingBox(Hero h) => new()
	{
		X = h.Face > 0 ? h.X + h.W - 4 : h.X + 4 - Feel.Reach,
		Y = h.Y - 5,
		W = Feel.Reach,
		H = h.H + 8,
	};

	void Strike()
	{
		var h = Hero;
		var area = SwingBox(h);
		foreach (var f in Boss == null ? Foes : Foes.Append(Boss))
		{
			if (h.Struck.Contains(f) || !area.Overlaps(f) || f is Boss { State: BossState.Sleep or BossState.Dying })
				continue;
			h.Struck.Add(f);
			f.Hp--;
			f.HurtT = 0.14;
			StopT = 0.045;
			Puff(FxKind.Spark, (h.MidX + h.Face * 18 + f.MidX) / 2, Math.Max(f.Y + 4, Math.Min(f.Y + f.H - 4, h.MidY)));
			Sounds.Add("hit");
			if (f == Boss)
				continue;
			if (f.Kind == FoeKind.Moth)
			{
				f.Vx = h.Face * 150;
				f.Vy = -30;
			}
			if (f.Kind == FoeKind.Crawler)
				MoveBox(f, h.Face * 6, 0);
			if (f.Hp <= 0)
			{
				Puff(FxKind.Burst, f.MidX, f.MidY);
				Sounds.Add("break");
				if (h.Hp < h.MaxHp && Rand() < 0.4)
					Drops.Add(new Drop { X = f.MidX - 4, Y = f.MidY - 4, W = 8, H = 8, Vy = -120, T = 9 });
			}
		}
		Foes.RemoveAll(f => f.Hp <= 0);
		if (Day != null && !h.Struck.Contains("pumps"))
			WakeMachine(area);
		if (Pump != null && !h.Struck.Contains("pump") && area.Overlaps(Pump))
		{
			h.Struck.Add("pump");
			WakePump();
		}

		// 用扳手敲鏽牆只會響，提醒玩家要找別的方法
		var tx = World.Cell(h.Face > 0 ? area.X + area.W : area.X);
		var ty = World.Cell(h.MidY);
		if (!h.Struck.Contains("rust") && World.At(tx, ty) == 'X')
		{
			h.Struck.Add("rust");
			Sounds.Add("clank");
			Puff(FxKind.Spark, h.MidX + h.Face * 20, h.MidY);
			Say(h.HasDash ? "用衝刺撞開它。" : "鏽得太厚，扳手敲不開，要更大的衝力。");
		}
	}

	void BreakRust(int tx, int ty)
	{
		foreach (var c in World.RustCluster(tx, ty))
		{
			World.Grid[c.Y, c.X] = '.';
			Puff(FxKind.Burst, c.X * Tile + 8, c.Y * Tile + 8);
		}
		Broken.Add((tx, ty));
		if (Valve != null)
			OpenGate();
		Shake = 0.6;
		StopT = 0.06;
		Sounds.Add("break");
	}

	void PickUp(Marker m)
	{
		if (!Taken.Add(m.Id))
			return;
		Hero.Vx = 0;
		switch (m.Ch)
		{
			case 'D':
				Hero.HasDash = true;
				break;
			case 'C':
				Hero.HasShade = true;
				break;
			case 'j':
				Hero.HasBoost = true;
				Taken.Add("boost");
				SetDoors();
				break;
			case 'H':
				Hero.MaxHp++;
				break;
		}
		Hero.Hp = Hero.MaxHp;
		Got = m.Ch;
		Go(Mode.Got);
		SaveNow = true;
		Sounds.Add("item");
	}

	void Rest(Marker m)
	{
		Hero.Hp = Hero.MaxHp;
		Respawn = new Spot { X = m.Tx * Tile + 3, Y = (m.Ty + 1) * Tile - Feel.H };
		EnterRoom(Room);
		Fade = 0.6;
		SaveNow = true;
		Puff(FxKind.Charge, Hero.MidX, Hero.MidY);
		Sounds.Add("save");
		Say("電充飽了，進度已存。");
	}

	void Finish()
	{
		Done = true;
		Act = 1;
		SetDoors();
		Tell(Scene.Ending, Story.Ending, Mode.End);
		SaveNow = true;
		Sounds.Add("item");
	}

	void PullLever()
	{
		Taken.Add("lever");
		DoorOpen = false;
		SetDoors();
		Shake = 0.8;
		SaveNow = true;
		Sounds.Add("gate");
		Tell(Scene.Talk, Story.Door.Shut);
	}

	void HurtHero(double fromX, bool always = false)
	{
		var h = Hero;
		if (!always && (h.SafeT > 0 || h.DashT > 0))
			return;
		h.Hp--;
		h.SafeT = Feel.Safe;
		h.StunT = 0.18;
		h.DashT = 0;
		h.Vx = h.MidX < fromX ? -150 : 150;
		h.Vy = -170;
		h.Ground = false;
		StopT = 0.08;
		Shake = 0.5;
		Puff(FxKind.Spark, h.MidX, h.MidY);
		Sounds.Add("hurt");
		if (h.Hp <= 0)
		{
			Go(Mode.Dead);
			Deaths++;
			LeaveCell();
			Puff(FxKind.Burst, h.MidX, h.MidY);
			Sounds.Add("dead");
		}
	}

	// 倒下後回到上次的充電站，拿到的東西和地圖都留著
	void Revive()
	{
		var h = Hero;
		var start = Start();
		h.X = Respawn?.X ?? start.Tx * Tile + 3;
		h.Y = Respawn?.Y ?? start.Ty * Tile;
		h.Vx = 0;
		h.Vy = Respawn?.Vy ?? 0;
		h.StunT = h.DashT = 0;
		h.SafeT = 1;
		h.Hp = h.MaxHp;
		Mode = Mode.Play;
		Safe = new Spot { X = h.X, Y = h.Y };
		EnterRoom(World.RoomAt(h.MidX, h.MidY));
		if (Lost != null) // 放在 EnterRoom 後面，才不會被房間自己的訊息蓋掉
			Say(Story.Lost.Left, 5);
	}
}
