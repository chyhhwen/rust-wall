using System;
using System.Collections.Generic;
using System.Linq;
// 井底到結局：阿讓和深閥、逃水、流十天。

public partial class Game
{
	// ---- 井底：阿讓和深閥 ----
	// 他拉得越緊，鏽長得越快。撞開三個側溝的閘門，水有地方流，他才會鬆手。

	public int GatesOpen() => Broken.Count(b => World.RoomAt(b.X * Tile, b.Y * Tile)?.Id == "bottom");

	void OpenGate()
	{
		var n = GatesOpen();
		World.Level = 0;
		Valve.Sealed = 0;
		SaveNow = true;
		Sounds.Add("water");
		Say(Story.Valve.Open[n - 1], 4.5);
		if (n == 3)
		{
			Valve.State = ValveState.Look;
			Valve.T = 4;
		}
	}

	// 回傳 true 表示這一格玩家正拉著拉桿，不能動
	bool UpdateValve(double dt)
	{
		var h = Hero;
		var v = Valve;
		v.T -= dt;
		if (v.State == ValveState.Pull)
		{
			if (!v.Told && h.X > (Room.X * CellW + 9) * Tile)
			{
				v.Told = true;
				Sounds.Add("stop");
				Say(Story.Valve.Start, 4);
			}
			if (!v.Told)
				return false;
			World.Level += dt * 0.4 * (1 + GatesOpen() * 0.25);
			if (h.Soft.Count > 0)
				HurtHero(h.MidX - h.Face);
			// 整條路都封死的話，他會手滑一下，水沖掉鏽，讓玩家再試
			if (World.Level > 6)
			{
				v.Sealed += dt;
				if (v.Sealed > 1.6)
				{
					World.Level = 0;
					v.Sealed = 0;
					Shake = 0.5;
					Sounds.Add("water");
					HurtHero(h.MidX - h.Face);
					if (Mode == Mode.Play)
						Say(Story.Valve.Slip, 3);
				}
			}
		}
		if (v.State == ValveState.Look && v.T <= 0 && h.Ground)
		{
			v.State = ValveState.Swap;
			Tell(Scene.Talk, Story.Valve.Ask);
			return true;
		}
		if (v.State != ValveState.Hold)
			return false;

		// 拉著的時候阿讓唸值班簿，一頁一頁過。唸完最後一頁，沒有提示：要玩家自己放手
		var last = v.Page == Story.Valve.Book.Length - 1;
		v.Time += dt;
		if (!last && v.Time > Story.Valve.Book[v.Page].Length * 2.1 + 1)
		{
			v.Page++;
			v.Time = 0;
			Sounds.Add("swing");
		}
		if (Held(Keys.Up))
			return true;
		if (last && v.Time > 1.5)
			LetGo();
		else
		{
			v.State = ValveState.Swap;
			v.Time = 0;
			Say(Story.Valve.Early, 3);
		}
		return true;
	}

	void HoldValve(Marker m)
	{
		Valve.State = ValveState.Hold;
		Valve.Time = 0;
		Near = "";
		Hero.X = m.Tx * Tile + 3;
		Hero.Vx = Hero.Vy = 0;
		Hero.Face = 1;
		Hero.AttackT = Hero.Swing = 0;
		Sounds.Add("stop");
	}

	void LetGo()
	{
		Taken.Add("valve");
		Valve = null;
		SaveNow = true;
		Shake = 1;
		Sounds.Add("break");
		Sounds.Add("water");
		for (var i = 0; i < 14; i++)
			Puff(FxKind.Charge, Hero.MidX + (i - 7) * 12, Hero.Y + 10);
		Tell(Scene.Talk, Story.Valve.Confess);
	}

	// ---- 逃水：從舊井筒跑回那扇門 ----
	// 數字是每個房間水漲多快（像素/秒）。水淹過半個身體才會受傷，倒下就從這個房間的入口再來。
	// 進了寢室燈就滅，不能衝刺也不能噴。

	static readonly Dictionary<string, double> FloodSpeed = new()
	{
		["gap"] = 44, ["mouth"] = 44, ["descent"] = 32, ["beds"] = 10, ["boiler"] = 10, ["passage"] = 7.5, ["kitchen"] = 7, ["stairs"] = 38, ["door"] = 0,
	};

	void StartFlee(Room next)
	{
		var h = Hero;
		Flee = null;
		h.Out = false;
		if (!Taken.Contains("act5") || Taken.Contains("found") || !FloodSpeed.TryGetValue(next.Id, out var speed))
			return;
		if (next.Id != "gap" && !Taken.Contains("flee"))
			return;
		if (Taken.Add("flee"))
		{
			Say(Story.Flee.Start, 4);
			TakeCell();
		}
		if (next.Id == "beds" && Taken.Add("out"))
		{
			Say(Story.Flee.Out, 5);
			Sounds.Add("stop");
		}
		h.Out = next.Look == "dorm" && next.Id != "descent";
		Respawn = new Spot { X = h.X, Y = h.Y, Vy = Math.Min(0, h.Vy) }; // 從下面跳上來的，倒下再來也要有往上的力
		SaveNow = true;
		Flee = new Flee { Y = (next.Y + next.H) * CellH * Tile + 20, V = speed };
	}

	void UpdateFlee(double dt)
	{
		var h = Hero;
		var f = Flee;
		f.T += dt;
		f.Y -= f.V * dt;
		if (Room.Id == "door")
		{
			// 站在門前，水慢慢漲到腰
			f.Y = (Room.Y * CellH + 15) * Tile - Math.Min(13, 3 + f.T * 0.5);
			if (f.Knocks >= 3 && f.T > 14 && !f.Hinted)
			{
				f.Hinted = true;
				Say(Story.Flee.Hint, 4);
			}
		}
		else if (h.Y + h.H * 0.45 > f.Y)
			HurtHero(h.MidX - h.Face);
	}

	void KnockDoor()
	{
		if (Msg != null && Flee.Knocks > 0)
			return;
		Sounds.Add("knock");
		Say(Story.Flee.Knock[Math.Min(Flee.Knocks, 2)], 2.6);
		Flee.Knocks++;
	}

	void PlayVoice()
	{
		Sounds.Add("clank");
		if (Flee != null && Room.Id == "door" && Hero.X < (Room.X * CellW + 9) * Tile)
			Tell(Scene.Talk, Story.Flee.Voice, Found);
		else if (Day?.N == 3 && Room.Id == "core")
			Tell(Scene.Talk, Story.Speak, () => StartDay(7));
		else
			Say(Story.Roll.Voice, 2);
	}

	void Found()
	{
		Taken.Add("found"); // 這裡不存檔，第一天開始才存。中途關掉的話，還可以再放一次錄音
		Flee = null;
		SetDoors();
		Hero.X = (Room.X * CellW + 9.5) * Tile; // 讓開，水從旁邊衝出去
		Hero.Vx = 0;
		Hero.Face = -1;
		Shake = 1;
		Sounds.Add("gate");
		Sounds.Add("water");
		for (var i = 0; i < 16; i++)
			Puff(FxKind.Burst, (Room.X * CellW + 5) * Tile + i * 3, (Room.Y * CellH + 14) * Tile - i % 5 * 7);
		Tell(Scene.Talk, Story.Flee.Found, () => StartDay(1));
	}

	// ---- 流十天 ----
	// 第 1、7 天是夜班：三台抽水機會輪流卡停，敲一下就醒。第 3 天有人要來關閥。第 10 天回井口熄燈。

	// 夜班多長、每幾秒停一台
	public static readonly Dictionary<int, Night> Nights = new() { [1] = new(45, 8), [7] = new(60, 4.6) };
	public const double Patience = 12; // 一台停超過這麼多秒，水就停一下

	public List<Marker> Machines() => World.Markers.FindAll(m => m.Ch == 'y');

	Day NewDay(int n) => new() { N = n, Stops = new double[Machines().Count] };

	void StartDay(int n)
	{
		var core = World.Find("core");
		var h = Hero;
		Day = NewDay(n);
		Power = 1;
		h.X = (core.X * CellW + (n == 3 ? 12 : 22)) * Tile;
		h.Y = (core.Y * CellH + 15) * Tile - h.H;
		h.Vx = h.Vy = 0;
		h.Face = 1;
		h.Out = false;
		h.Hp = h.MaxHp;
		h.StunT = h.DashT = 0;
		Safe = new Spot { X = h.X, Y = h.Y };
		Respawn = new Spot { X = h.X, Y = h.Y };
		Msg = null;
		EnterRoom(core);
		SaveNow = true;
		Tell(n == 3 ? Scene.Talk : Scene.Day, Story.Days[n], () =>
		{
			if (n == 10)
				Say(Story.Night.Home, 5);
		});
	}

	// 回傳 true 表示小提掛在鉤子上，不能動
	bool UpdateDay(double dt)
	{
		var d = Day;
		if (d.State == DayState.Hang)
		{
			d.Hold = Held(Keys.Cover) ? d.Hold + dt : 0;
			Hero.Covered = Held(Keys.Cover);
			if (d.Hold > 1.2)
			{
				d.State = DayState.Dark;
				d.T = 0;
				Sounds.Add("stop");
			}
			return true;
		}
		if (d.State == DayState.Dark)
		{
			d.T += dt;
			if (d.T > 2.2)
			{
				Day = NewDay(11);
				SaveNow = true;
				Ending = Ending.Out;
				Act = 6;
				Tell(Scene.Out, Story.Out, Mode.End);
			}
			return true;
		}
		if (!Nights.TryGetValue(d.N, out var night))
			return false;
		d.T += dt;
		d.Wait -= dt;
		if (d.Wait <= 0)
		{
			int[] running = [.. Enumerable.Range(0, d.Stops.Length).Where(i => d.Stops[i] == 0)];
			d.Wait = night.Every;
			if (running.Length > 0)
			{
				d.Stops[running[(int)(Rand() * running.Length)]] = 0.01;
				Sounds.Add("stop");
				if (Msg == null)
					Say(Story.Night.Stall, 1.6);
			}
		}
		for (var i = 0; i < d.Stops.Length; i++)
		{
			if (d.Stops[i] == 0)
				continue;
			d.Stops[i] += dt;
			// 第七天晚上，鎮上有人替你敲醒一台
			if (d.N == 7 && !d.Helped && d.T > 26 && d.Stops[i] > 2.5)
			{
				d.Helped = true;
				d.Stops[i] = 0;
				Sounds.Add("echo");
				Say(Story.Night.Help, 5);
			}
			if (d.Stops[i] > Patience)
			{
				d.Stops[i] = 0;
				d.T = Math.Max(0, d.T - 6);
				Shake = 0.6;
				Sounds.Add("gate");
				Say(Story.Night.Slow, 3);
			}
		}
		if (d.T > night.Long)
			Tell(Scene.Day, Story.Night.Dawn, () => StartDay(d.N == 1 ? 3 : 10));
		return false;
	}

	void WakeMachine(Box area)
	{
		var all = Machines();
		for (var i = 0; i < all.Count; i++)
		{
			var m = all[i];
			if (m.Room != Room || !area.Overlaps(new Box { X = m.Tx * Tile - 12, Y = m.Ty * Tile - 26, W = 40, H = 42 }))
				continue;
			var stopped = Day.Stops[i] > 0;
			Hero.Struck.Add("pumps");
			Sounds.Add(stopped ? "break" : "clank");
			Puff(stopped ? FxKind.Burst : FxKind.Spark, m.Tx * Tile + 8, m.Ty * Tile - 4);
			Day.Stops[i] = 0;
		}
	}

	// 總閥一直都可以關
	void NearValve(double dt)
	{
		Near = Day.N == 3 ? "{voice}　讓阿沉把話講完" : "關上總閥（按住）";
		Day.Hold = Held(Keys.Up) ? Day.Hold + dt : 0;
		if (Day.Hold > 1.5)
			EndShut();
	}

	void EndShut()
	{
		Ending = Ending.Shut;
		Act = 6;
		Sounds.Add("stop");
		Tell(Scene.Shut, Story.Shut, Mode.End);
	}

	void Hang(Marker m)
	{
		Day.State = DayState.Hang;
		Day.Hold = 0;
		Hero.X = m.Tx * Tile + 3;
		Hero.Y = (m.Ty - 5) * Tile;
		Hero.Vx = Hero.Vy = 0;
		Hero.Face = 1;
		Hero.Ground = true;
		Near = "{cover}　熄燈（按住）";
		Sounds.Add("clank");
	}
}
