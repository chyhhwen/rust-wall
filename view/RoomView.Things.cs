using System;
using System.Collections.Generic;
using Godot;
using static Sprites;

// 會動的東西：水、機器、敵人、主角、鎮上的人
public partial class RoomView
{
	// 主角每一格：身體往右、往下幾像素，頭往右、往下幾像素，遮光罩用第幾格。背囊和遮光罩照這個跟著動
	readonly record struct Move(int X, int Y, int HeadX, int HeadY, int Shade);

	static readonly Dictionary<string, Move[]> Moves = new()
	{
		["idle"] = [new(0, 0, 0, 0, 0), new(0, 0, 0, 0, 0), new(0, 1, 0, 1, 0), new(0, 1, 0, 1, 0), new(0, 0, 0, 0, 0), new(0, 0, 0, 0, 0), new(0, 1, 0, 1, 0), new(0, 1, 0, 1, 0)],
		["run"] = [new(0, 0, 1, 0, 1), new(0, -1, 1, -1, 1), new(0, -1, 1, -1, 1), new(0, 0, 1, 0, 1), new(0, 0, 1, 0, 1), new(0, -1, 1, -1, 1), new(0, -1, 1, -1, 1), new(0, 0, 1, 0, 1)],
		["air"] = [new(0, 0, 1, 0, 2), new(0, 0, 1, 0, 2), new(0, 0, 1, 0, 2), new(0, 0, 1, 0, 2), new(0, 0, 0, 0, 3), new(0, 0, 0, 0, 3), new(0, 0, 0, 0, 3), new(0, 0, 0, 0, 3)],
		["swing"] = [new(-1, 1, 0, 1, 1), new(-2, 1, -1, 1, 1), new(0, 0, 0, 0, 2), new(1, 1, 1, 1, 2), new(1, 1, 2, 2, 4), new(1, 1, 2, 2, 4), new(1, 1, 2, 2, 4), new(-2, 0, 0, 0, 1)],
		["work"] = [new(1, 5, 0, 0, 0), new(1, 5, 0, 0, 0), new(1, 6, 0, 0, 0), new(1, 6, 0, 0, 0), new(1, 6, 0, 0, 0), new(1, 6, 0, 0, 0), new(1, 5, 0, 0, 0), new(1, 5, 0, 0, 0)],
		["dash"] = [new(0, 0, 6, 4, 5)],
		["pull"] = [new(-4, 1, 0, 0, 0), new(-5, 1, 0, 0, 0), new(-4, 1, 0, 0, 0), new(-4, 1, 0, 0, 0)],
	};
	static readonly int[] SwingFrames = [1, 2, 3, 4, 4, 5, 6, 7]; // 規則一按就打到，往後拉只留一格

	static readonly Color ClearWater = new("#7fb0ba"), ClearLit = new("#e8f2ea"), Mist = new("#c9e2e8", 0.85f), JetTone = new(1, 1, 1, 0.8f);
	static readonly Color Hurt = new(8, 8, 8), HalfDead = new(1.12f, 0.82f, 0.78f), HotBeam = new("#e08a68"), DullLight = new("#6d3f23"), Flood = new("#7a3c22", 0.78f);
	static readonly (int X, int Y, int Frame)[] ClockRust = [(-6, 3, 3), (5, 0, 2), (0, 9, 3), (-4, -5, 2), (5, 9, 1)];
	static readonly int[] CrowdGaps = [0, 3, -2, 4, 1, -3, 2, -1, 3]; // 站得不要太整齊
	readonly Vector2[] _cone = new Vector2[4];

	void DrawThings()
	{
		var on = _things;
		DrawCells(on);
		if (Game.Pump != null)
			DrawPump(on);
		if (Game.Room.Id == "bottom")
			DrawBottom(on);
		if (Game.Brush != null)
			DrawBrush(on);
		foreach (var f in Game.Foes)
			DrawFoe(on, f);
		if (Game.Boss != null)
			DrawBoss(on);
		if (Game.Roll != null)
			DrawRoll(on);
		foreach (var d in Game.Drops)
			if (d.T > 2 || (int)(_t * 12) % 2 != 0)
				Put(on, "charge", d.MidX, d.MidY, Frame());
		if (Game.Day != null || Game.Pages == Story.Flee.Found)
			DrawTown(on);
		if (Game.Lost is { } lost) // 不看在哪一間：在別間就在鏡頭外面，在門口的兩邊都看得到
			Put(on, "lost_cell", lost.X + 5, lost.Y + Feel.H, Frame(4));
		DrawPuffs(on);
		DrawHero(on);
		if (Game.Flee != null)
			(_flood, _drain) = (Game.Flee.Y, 0);
		if (_flood > 0)
			DrawFlood(on);
		foreach (var s in Game.Shots)
			if (s.Kind == ShotKind.Drop)
				Put(on, "drop", s.MidX, s.MidY, Frame(12));
			else
				Put(on, "wave", s.MidX, s.Y + s.H, Frame(14), s.Vx < 0);
		foreach (var b in _bits)
		{
			var q = Math.Ceiling(b.Size * (0.4 + 0.6 * b.T / b.Life));
			Dot(on, b.X - q / 2, b.Y - q / 2, q, q, b.Color);
		}
	}

	// 水和會變硬的鏽，一格一格看
	void DrawCells(CanvasItem on)
	{
		var r = Game.Room;
		var world = Game.World;
		var x0 = World.Cell(Cam().X);
		// 水快停的時候，鏽會先冒出小芽
		var left = world.Clean ? 99 : Game.FlowSecs - Game.Tide % Game.TideSecs;
		for (var ty = r.Y * World.CellH; ty < (r.Y + r.H) * World.CellH; ty++)
			for (var tx = Math.Max(x0, r.X * World.CellW); tx < Math.Min(x0 + World.CellW + 1, (r.X + r.W) * World.CellW); tx++)
			{
				var x = tx * Tile + 8;
				var y = (ty + 1) * Tile;
				var kind = (int)(Noise(tx, ty) * 4);
				switch (world.At(tx, ty))
				{
					case '^':
						Put(on, "water_acid", x, y, Frame());
						break;
					case '~':
						Put(on, world.Clean ? "water_clean" : "water_dirty", x, y, Frame(world.Flow ? 14 : 3));
						break;
					case '%':
						if (world.Solid(tx, ty))
							Put(on, "worm_hard", x, y, kind);
						else
							Put(on, "worm_soft", x, y, Frame(10) + kind);
						break;
					case '&':
						if (world.Solid(tx, ty))
							Put(on, "crust", x, y, kind);
						else if (left < 0.9)
							Put(on, "sprout", x, y, (int)((1 - left / 0.9) * 4));
						break;
					case '*':
						var wait = world.Order[World.Key(tx, ty)] - world.Level;
						if (world.Solid(tx, ty))
							Put(on, "crust", x, y, kind);
						else if (wait < 0.7)
							Put(on, "sprout", x, y, Math.Clamp((int)((0.7 - wait) * 6), 0, 3));
						break;
				}
			}
		if (r.Id == "pump" && world.Shut.Contains('I'))
			Put(on, "thick_rust", Corner().X + r.W * World.CellW * Tile - 14, Corner().Y + 15 * Tile);
	}

	// 鐘和鏽牆壞掉的圖各有三張：沒撞過、撞過、快壞了
	static int Worn(int hits, int all) => (hits * 2 + all - 1) / all;

	void DrawPump(CanvasItem on)
	{
		var p = Game.Pump;
		var foot = p.Y + p.H;
		var running = Game.World.Flow;
		var over = Game.Taken.Contains("pump");
		var top = Corner().Y + 4 * Tile;
		for (var py = foot - 89; py > top; py -= 16)
		{
			var part = (float)Math.Min(16, py - top); // 最上面那一節只畫到天花板
			Region(on, "pump_pipe", p.X + 63 - 10, py - part, new Rect2(0, 16 - part, 20, part));
		}
		Put(on, over ? "pump_done" : running ? "pump_on" : "pump_off", p.X + 37, foot, Frame(running ? 14 : 5));
		var x = p.X + 1;
		var y = p.Y + 18;
		if (over)
			Put(on, "clock_broken", x, y);
		else
		{
			Put(on, running ? $"clock_{Worn(p.Hits, Game.ClockHits)}" : "clock_dull", x, y);
			var a = Game.Tide / Game.FlowSecs * Math.Tau;
			Line(on, x, y, x + Math.Sin(a) * 6, y - Math.Cos(a) * 6, Red);
			Line(on, x, y, x, y - 5, Ink);
			if (!running || p.Guard) // 水停了，鐘被鏽包住
				foreach (var (dx, dy, frame) in ClockRust)
					Put(on, "lumps", x + dx, y + dy, frame);
		}
		foreach (var j in Game.Jets) // 先冒小煙，再噴出來
			Put(on, "steam", j.X, foot, j.T < 0.6 ? (int)(j.T / 0.6 * 3) : 3 + Math.Min(4, (int)((j.T - 0.6) * 10)), false, JetTone);
	}

	// 井底：深閥、拉桿、阿讓。每開一個閘門，地上就多一條水
	void DrawBottom(CanvasItem on)
	{
		var left = Corner().X;
		var ground = Corner().Y + 15 * Tile;
		var x = left + 30 * Tile + 8;
		var state = Game.Valve?.State;
		var over = Game.Taken.Contains("valve");
		var open = over ? 3 : Game.GatesOpen();
		if (open > 0)
			DrawStream(on, 0, left + 14 * Tile, x - 40, ground);
		if (open > 1)
			DrawStream(on, 1, x + 30, left + 46 * Tile, ground);
		if (open > 2)
			DrawStream(on, 2, left + 4 * Tile, x + 60, ground);
		if (over)
			Put(on, "steam", x + 24, ground - 30, 4 + Frame() % 3, false, Mist);
		Put(on, "deep_valve", x + 9, ground);
		Put(on, over ? "deep_lever_2" : state == ValveState.Swap ? "deep_lever_1" : "deep_lever_0", x + 12, ground - 34);
		if (state != ValveState.Hold)
			Put(on, "logbook", x + 54, ground - 20);
		if (over && Game.Mode != Mode.Tell)
			return;
		if (state is ValveState.Pull or ValveState.Look)
			Put(on, "arang_pull", x - 27, ground, Frame(12));
		else
			Put(on, over && Game.Page is > 0 and < 7 ? "arang_sit" : "arang_read", x + 74, ground, Frame(6), true);
	}

	void DrawStream(CanvasItem on, int k, double from, double to, double ground)
	{
		var wide = to - from;
		Dot(on, from, ground - 3 - k, wide, 3 + k, ClearWater);
		for (var i = 0; i < 9; i++)
			Dot(on, from + (i * 71 + _t * 130) % (wide - 26), ground - 3 - k, 22, 1, ClearLit);
	}

	void DrawBrush(CanvasItem on)
	{
		var b = Game.Brush;
		var shaking = b.State is BrushState.Wind or BrushState.Scrub;
		var x = b.MidX + (shaking ? Px(Math.Sin(_t * 50)) : 0);
		var speed = b.State switch { BrushState.Charge => 40, BrushState.Wind => 26, BrushState.Scrub => 10, BrushState.Stuck => 5, _ => 0 };
		Bend(on, b.State == BrushState.Stuck ? "scrubber_stuck" : "scrubber", x, b.Y + b.H, Frame(speed), b.Dir < 0, _big.Bend(4), 0, 40);
	}

	void DrawFoe(CanvasItem on, Foe f)
	{
		var y = f.Y + f.H;
		var tint = f.HurtT > 0.07 ? Hurt : Colors.White; // 被打到時閃一下白，後半段要看得到它往後頓
		var x = f.MidX + Flinch(f);
		switch (f.Kind)
		{
			case FoeKind.Crawler:
				Put(on, "crawler", x, y, (int)(f.T * 10), f.Vx < 0, tint);
				break;
			case FoeKind.Moth:
				Put(on, "moth", x, y + 2, (int)(f.T * 24), Game.Hero.X < f.X, tint);
				break;
			case FoeKind.Turret:
				Bend(on, f.T > 1.8 ? "turret_spit" : "turret", f.MidX, y, (int)(f.T * 12), Game.Hero.MidX < f.MidX, (int)Flinch(f), f.HurtT > 0 ? -1 : 0, 14, tint);
				break;
		}
	}

	// 被打到往後一頓，6 像素（頭目重，4 像素），0.14 秒彈回來
	double Flinch(Foe f) => f.HurtT <= 0 ? 0 : Px((f is Boss ? 4 : 6) * f.HurtT / 0.14) * (f.MidX < Game.Hero.MidX ? -1 : 1);

	void DrawBoss(CanvasItem on)
	{
		var b = Game.Boss;
		var (id, speed) = b.State switch
		{
			BossState.Sleep => ("gatekeeper_sleep", 7),
			BossState.Wind or BossState.Dying => ("gatekeeper_wind", 24),
			BossState.Charge or BossState.Slam => ("gatekeeper_charge", 20),
			_ => ("gatekeeper_idle", 7),
		};
		// 剩一半電，整台燒紅
		var tint = b.HurtT > 0.07 ? Hurt : b.Hp <= Game.BossHp / 2 ? HalfDead : Colors.White;
		var x = b.MidX + (b.State == BossState.Wind ? Px(Math.Sin(_t * 55)) : 0);
		Bend(on, id, x, b.Y + b.H, Frame(speed), b.Face < 0, Math.Clamp(_big.Bend(5) + (int)Flinch(b), -5, 5), _big.Tall, 40, tint);
	}

	void DrawRoll(CanvasItem on)
	{
		var b = Game.Roll;
		var r = Game.Room;
		var hot = b.State is RollState.Chase or RollState.Drop or RollState.Listen;
		var x = Px(b.X + (b.State == RollState.Drop && b.T > 0 ? Math.Sin(_t * 70) * 1.4 : 0));
		var foot = b.Y + b.Claw + 22;
		Dot(on, (r.X * World.CellW + 2) * Tile, b.Y - 3, (r.W * World.CellW - 4) * Tile, 3, Steel);
		// 照下來的光，找到人會變紅
		for (var i = 0; i < 8; i++)
		{
			var top = (float)(b.Y + 18 + i * 18);
			_cone[0] = new Vector2(x - 8 - i * 5, top);
			_cone[1] = new Vector2(x + 8 + i * 5, top);
			_cone[2] = new Vector2(x + 13 + i * 5, top + 18);
			_cone[3] = new Vector2(x - 13 - i * 5, top + 18);
			on.DrawColoredPolygon(_cone, new Color(hot ? HotBeam : Glow, (float)(0.3 - i * 0.036)));
		}
		Dot(on, x - 6, b.Y + 16, 2, foot - 30 - b.Y, Steel);
		Dot(on, x + 4, b.Y + 16, 2, foot - 30 - b.Y, Steel);
		Put(on, "claw", x, foot + (b.Claw > 0 ? 3 : 0));
		Put(on, hot ? "caller_hot" : "caller", x, b.Y, Frame(hot ? 12 : 6));
		var beds = Game.Beds();
		for (var i = 0; i < 7; i++) // 點名板，答到一個亮一格
			Dot(on, x - 10 + i * 3, b.Y + 13, 2, 3, i < 6 && Game.Taken.Contains(beds[i].Id) ? Teal : hot ? Red : DullLight);
	}

	void DrawHero(CanvasItem on)
	{
		var h = Game.Hero;
		var dead = Game.Mode == Mode.Dead;
		// 不會受傷的時候一閃一閃。剛被打飛和停頓的那幾格不閃，那一下最要看得到人
		if (h.SafeT > 0 && h.StunT <= 0 && Game.StopT <= 0 && Game.Mode == Mode.Play && (int)(h.SafeT * 18) % 2 != 0)
			return;
		var state = Game.Day?.State ?? DayState.None;
		if (state != DayState.None) // 掛上去的是提燈，人站在旁邊等天亮
		{
			Put(on, IsDark() ? "hung_lamp_out" : "hung_lamp", _foot.X + Px(_hang.At), h.Y - 4);
			Put(on, "hero_bag", _foot.X - 26, h.Y + 96 + Moves["idle"][Frame(6) % 8].Y);
			Put(on, "hero_wait", _foot.X - 26, h.Y + 96, Frame(6));
			return;
		}
		var (pose, f) = Pose(h);
		var flip = _face < 0;
		var dashing = pose == "dash";
		var moves = Moves[pose];
		var move = moves[f % moves.Length];
		var late = pose == "run" ? moves[(f + 7) % 8] : move; // 背囊慢一格才跟著上下
		var pack = h.HasBoost ? "hero_pack2" : h.HasDash ? "hero_pack" : "hero_bag";
		var sink = pack == "hero_bag" ? late.Y : Math.Min(late.Y, 3); // 鍋爐比布背囊長，蹲下時不能插進地板
		// 趴著衝的時候整個人一起位移，其他時候只有上半身歪，歪不下的才整個人動
		var most = _reel < ReelSecs ? 7 : 3; // 深閥放手往後倒，歪得最多
		var sway = Math.Clamp((int)Px(_body.Lean), -most - 3, most + 3);
		var lean = dashing ? 0 : Math.Clamp(sway, -most, most);
		var tall = dashing ? 0 : _body.Tall;
		var x = _foot.X + (pose == "pull" && Straining ? -sway : sway - lean); // 抓著東西的時候手不動，往前撐的是腳
		foreach (var g in _ghosts)
		{
			var faint = new Color(1, 0.78f, 0.5f, (float)(0.55 * (1 - g.T / GhostSecs)));
			Put(on, pack + "_dash", g.Foot.X, g.Foot.Y, 0, g.Face < 0, faint);
			Put(on, "hero_dash", g.Foot.X, g.Foot.Y, g.Frame, g.Face < 0, faint);
		}
		var (dx, dy) = (Math.Clamp(Px(_packX.At), -2, 2), Math.Clamp(Px(_packY.At), -2, 2));
		if (dashing && pack == "hero_bag") // 布背囊沒有趴著的圖，只有倒下時會用到：平放在背上
			Put(on, pack, x + 6 * _face, _foot.Y + 1, 0, flip);
		else
			Bend(on, dashing ? pack + "_dash" : pack, x + move.X * _face + dx, _foot.Y + sink + (pack == "hero_bag" || dy < 0 ? dy : Math.Min(dy, 3 - sink)), 0, flip, lean, tall);
		Bend(on, IsDark() && pose is "idle" or "run" or "air" or "swing" ? $"hero_{pose}_out" : $"hero_{pose}", x, _foot.Y, f, flip, lean, tall);
		if (h.Covered && !dead)
			Put(on, "hero_shade", x + move.HeadX * _face + lean, _foot.Y + move.HeadY - tall, move.Shade, flip);
		if (pose == "swing")
			Put(on, "slash", x + _face * 2, _foot.Y - 9, f, flip);
	}

	// 主角現在是哪個姿勢、第幾格
	(string Pose, int Frame) Pose(Hero h)
	{
		if (Game.Mode == Mode.Dead) // 先跪下來，再趴下去
			return Game.ModeT < 0.22 ? ("work", 3) : ("dash", 0);
		if (_reel < ReelSecs) // 深閥放手：手還舉著人已經往後飛，一腳、再一腳，站住
			return _reel < 0.07 ? ("pull", 0) : _reel < 0.17 ? ("run", 3) : _reel < 0.31 ? ("run", 0) : ("idle", 0);
		if (_act == 'V' && _click == 3) // 總閥一鬆，人往後跌一步
			return ("run", 3);
		if (Straining && !_walking)
			return ("pull", Frame(_strain > 3 ? 12 : 6));
		var free = Game.Mode != Mode.Tell; // 講話時規則的速度和衝刺都還留著，可是人要站好
		if (free && h.DashT > 0)
			return ("dash", Frame(24));
		if (free && h.Swing > 0)
		{
			var i = (int)((1 - h.Swing / Feel.AttackTime) * 8);
			return ("swing", SwingFrames[_wasStruck > 0 ? Math.Max(i, 3) : i]); // 打中的那一格，扳手就要在那裡
		}
		if (free && (_air > 0.03 || !h.Ground && h.Vy < 0)) // 往上的馬上就是跳。往下的等一下，衝刺完會有一格沒踩到地
			return ("air", Frame(10) % 4 + (h.Vy < 0 ? 0 : 4));
		if (free && h.Ground && (h.Vx * h.Face < -10 || Math.Abs(h.Vx) <= 10 && (Math.Abs(_body.Lean) > 1.4 || _body.Tall < -1))) // 急停、轉身、重重落地：腳撐開
			return ("run", 3);
		if (free && Math.Abs(h.Vx) > 10) // 一按就要看到腳動
			return ("run", Mathf.PosMod((int)(h.X / 3) * h.Face, 8));
		if (_walking)
			return ("run", Frame(14));
		return (IsWorking() ? "work" : "idle", Frame(6));
	}

	// 放出燈裡的話：聲音從腰上的燈一圈一圈傳出去。畫在光的上面，暗的地方才看得到
	void DrawVoice()
	{
		var line = Game.Mode == Mode.Tell ? Game.Pages[Game.Page][0] : Game.Mode == Mode.Play ? Game.Msg?.Text : null;
		if (line != Story.Roll.Voice && line != Story.Flee.Voice[1][0])
			return;
		for (var i = 0; i < 3; i++)
		{
			var k = (_t * 0.8 + i / 3.0) % 1;
			_top.DrawArc(HipLamp(), 5 + Px(k * 34), 0, Mathf.Tau, 28, new Color(Glow, (float)(0.7 * (1 - k))), 1);
		}
	}

	void DrawPuffs(CanvasItem on)
	{
		foreach (var p in _puffs)
		{
			var from = new Rect2((int)(p.T / PuffFrame) * 58 + (p.Half > 0 ? 28 : 0), 0, p.Half == 0 ? 56 : 28, 18);
			Region(on, "dust", Px(p.X) - (p.Half > 0 ? 0 : 28), Px(p.Y) - 18, from);
		}
	}

	double _flood, _drain; // 水面在哪裡、門開了以後退了多久

	// 逃水時漲上來的髒水。只畫在沒有牆的格子裡
	void DrawFlood(CanvasItem on)
	{
		var r = Game.Room;
		var top = Px(_flood + _drain * 22); // 門開了以後，水往外退掉
		var x0 = World.Cell(Cam().X);
		for (var tx = Math.Max(x0, r.X * World.CellW); tx < Math.Min(x0 + World.CellW + 1, (r.X + r.W) * World.CellW); tx++)
			for (var ty = Math.Max(World.Cell(top), r.Y * World.CellH); ty < (r.Y + r.H) * World.CellH; ty++)
			{
				if (Game.World.Solid(tx, ty))
					continue;
				var y = Math.Max(top, ty * Tile);
				Dot(on, tx * Tile, y, Tile, (ty + 1) * Tile - y, Flood);
				if (y != top)
					continue;
				for (var i = 0; i < 4; i++) // 水面的浪
					Dot(on, tx * Tile + i * 4, top + Px(Math.Sin(_t * 4 + (tx * 4 + i) * 0.7)), 4, 2, RustLit);
			}
	}

	// 流十天的時候，總閥室和鐵門間裡的人
	void DrawTown(CanvasItem on)
	{
		var x = Corner().X;
		var ground = Corner().Y + 15 * Tile;
		var f = Frame(6);
		if (Game.Pages == Story.Flee.Found && Game.Room.Id == "door" && Game.Page > 2)
		{
			Put(on, "arang_sit", x + 72, ground, f, true);
			return;
		}
		var n = Game.Day?.N ?? 0;
		if (Game.Room.Id != "core" || n > 10)
			return;
		// 第三天講到第幾頁：人一頁一頁走掉，秀蘭走出來，再擺上瓶子
		var page = n == 3 && Game.Pages == Story.Speak ? Game.Page : 0;
		Put(on, n == 3 ? "arang_stand" : "arang_read", x + 22.3 * Tile, ground, f, true);
		if (n == 3)
		{
			for (var i = 0; i < 9 - page * 2; i++)
				Put(on, $"folk_{i % 5 + 1}", x + 38 + i * 15 + CrowdGaps[i], ground, f + i * 3);
			if (page < 2)
				Put(on, "youth_wrench", x + 14.4 * Tile, ground, f);
		}
		if (page > 1 || n == 10)
			Put(on, "xiulan", x + 16.4 * Tile, ground, f);
		// 欄杆和秀蘭的瓶子
		var rail = x + 19.6 * Tile;
		Put(on, "railing", rail, ground);
		if (page > 2 || n > 3)
			for (var i = 0; i < 4; i++)
				Put(on, i < 3 ? "bottle_red" : n == 10 ? "bottle_clear" : "bottle_empty", rail - 21 + i * 14, ground - 21);
	}
}
