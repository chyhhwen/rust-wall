using System;
using System.Linq;
// 小怪、鏽水，和頭目老柵。

public partial class Game
{
	void UpdateFoes(double dt)
	{
		var h = Hero;
		foreach (var f in Foes)
		{
			f.T += dt;
			f.HurtT = Math.Max(0, f.HurtT - dt);
			var dx = h.MidX - f.MidX;
			var dy = h.MidY - f.MidY;
			switch (f.Kind)
			{
				case FoeKind.Crawler when f.HurtT == 0:
					var ahead = World.Cell(f.Vx > 0 ? f.X + f.W + 1 : f.X - 1);
					var below = World.Cell(f.Y + f.H + 2);
					var edge = !World.Solid(ahead, below) && World.At(ahead, below) != '=';
					if (edge || MoveBox(f, f.Vx * dt, 0).Wall != null)
						f.Vx = -f.Vx;
					break;
				case FoeKind.Moth:
					dy -= 4;
					var d = Math.Sqrt(dx * dx + dy * dy);
					if (d == 0)
						d = 1;
					var chase = d < 125 && !h.Covered;
					var vx = chase ? dx / d * 58 : (f.Hx - f.X) * 0.8;
					var vy = chase ? dy / d * 58 : (f.Hy - f.Y) * 0.8;
					f.Vx = MoveToward(f.Vx, vx, 130 * dt);
					f.Vy = MoveToward(f.Vy, vy + Math.Sin(f.T * 5) * 22, 170 * dt);
					MoveBox(f, f.Vx * dt, f.Vy * dt);
					break;
				case FoeKind.Turret:
					if (Math.Abs(dx) >= 190 || Math.Abs(dy) >= 90)
						f.T = Math.Min(f.T, 1.4);
					else if (f.T > 2.3)
					{
						f.T = 0;
						Lob(f.MidX, f.Y, dx);
					}
					break;
			}
			if (h.Overlaps(f))
				HurtHero(f.MidX);
		}
		foreach (var d in Drops)
		{
			d.T -= dt;
			d.Vy = Math.Min(200, d.Vy + 500 * dt);
			if (MoveBox(d, 0, d.Vy * dt).Down)
				d.Vy = 0;
			if (h.Overlaps(d))
			{
				d.T = 0;
				h.Hp = Math.Min(h.MaxHp, h.Hp + 1);
				Sounds.Add("heal");
				Puff(FxKind.Charge, h.MidX, h.MidY);
			}
		}
		Drops.RemoveAll(d => d.T <= 0);
	}

	// 拋一滴鏽水，剛好落在 dx 遠的地方
	void Lob(double x, double y, double dx)
	{
		const double up = 230, gravity = 420;
		Shots.Add(new Shot { Kind = ShotKind.Drop, X = x - 4, Y = y - 4, W = 8, H = 8, Vx = dx / (2 * up / gravity), Vy = -up, G = gravity, T = 4 });
		Sounds.Add("spit");
	}

	void UpdateShots(double dt)
	{
		foreach (var s in Shots)
		{
			s.T -= dt;
			s.Vy += s.G * dt;
			var hit = MoveBox(s, s.Vx * dt, s.Vy * dt);
			if (hit.Wall != null || (hit.Down && s.Kind == ShotKind.Drop) || hit.Up)
			{
				s.T = 0;
				Puff(FxKind.Splash, s.MidX, s.Y + s.H);
			}
			if (hit.Down)
				s.Vy = 0;
			if (Hero.Overlaps(s))
				HurtHero(s.MidX);
		}
		Shots.RemoveAll(s => s.T <= 0);
	}

	// ---- 頭目：老柵 ----
	// 三招都先有預備動作（Wind），招式做完會停一下（Rest），那時最好打。

	void BossTo(BossState state, double t)
	{
		Boss.State = state;
		Boss.T = t;
	}

	void UpdateBoss(double dt)
	{
		var h = Hero;
		var b = Boss;
		var half = b.Hp <= BossHp / 2;
		b.T -= dt;
		b.HurtT = Math.Max(0, b.HurtT - dt);

		if (b.State == BossState.Sleep)
		{
			if (h.X > (Room.X * CellW + 4.5) * Tile)
			{
				World.Shut.Add('G');
				Shake = 0.7;
				Sounds.Add("gate");
				Say(Story.Boss.Wake, 2.6);
				BossTo(BossState.Wake, 1.3);
			}
			return;
		}
		if (b.State == BossState.Dying)
		{
			if (Math.Floor(b.T * 8) != Math.Floor((b.T + dt) * 8))
			{
				Puff(FxKind.Burst, b.X + Rand() * b.W, b.Y + Rand() * b.H);
				Sounds.Add("hit");
			}
			if (b.T <= 0)
			{
				Boss = null;
				BossDead = true;
				World.Shut.Remove('G');
				Shake = 1;
				SaveNow = true;
				Sounds.Add("break");
				Say("去右邊轉開總閥。", 5);
			}
			return;
		}
		if (b.Hp <= 0)
		{
			Shots.Clear();
			b.Vx = 0;
			Sounds.Add("dead");
			Say(Story.Boss.Down, 3);
			BossTo(BossState.Dying, 2.6);
			return;
		}

		if (half && !b.Asked)
		{
			b.Asked = true;
			Say(Story.Boss.Half, 2.6);
		}
		b.Vy += Feel.Gravity * dt;
		var hit = MoveBox(b, b.Vx * dt, b.Vy * dt, true);
		if (hit.Down)
			b.Vy = 0;

		switch (b.State)
		{
			case BossState.Wake:
			case BossState.Rest:
				b.Vx = 0;
				if (b.T <= 0)
				{
					BossMove[] moves = [.. new[] { BossMove.Charge, BossMove.Slam, BossMove.Spit }.Where(m => m != b.Last)]; // 不連做兩次一樣的
					b.Last = b.Turn == 0 ? BossMove.Charge : moves[(int)(Rand() * moves.Length)];
					b.Turn++;
					b.Face = h.MidX < b.MidX ? -1 : 1;
					BossTo(BossState.Wind, half ? 0.48 : 0.65);
					Sounds.Add("wind");
				}
				break;
			case BossState.Wind when b.T <= 0:
				BossStrike(b, half);
				break;
			case BossState.Charge when hit.Wall != null:
				Shake = 0.7;
				Sounds.Add("gate");
				Puff(FxKind.Dust, b.Face > 0 ? b.X + b.W : b.X, b.Y + b.H);
				BossTo(BossState.Rest, half ? 1.3 : 1.6);
				break;
			case BossState.Slam when hit.Down:
				Shake = 0.8;
				Sounds.Add("gate");
				foreach (var d in new[] { -1, 1 })
					Shots.Add(new Shot { Kind = ShotKind.Wave, X = b.MidX + d * 20 - 5, Y = b.Y + b.H - 11, W = 10, H = 11, Vx = d * 165, G = 600, T = 2.4 });
				BossTo(BossState.Rest, half ? 1.15 : 1.4);
				break;
		}
		if (h.Overlaps(new Box { X = b.X + 5, Y = b.Y + 6, W = b.W - 10, H = b.H - 6 }))
			HurtHero(b.MidX);
	}

	// 預備動作做完，出招
	void BossStrike(Boss b, bool half)
	{
		var dx = Hero.MidX - b.MidX;
		switch (b.Last)
		{
			case BossMove.Charge:
				b.Vx = b.Face * (half ? 248 : 205);
				BossTo(BossState.Charge, 3);
				break;
			case BossMove.Slam:
				b.Vy = -400;
				b.Vx = dx / (800 / Feel.Gravity);
				BossTo(BossState.Slam, 3);
				break;
			case BossMove.Spit:
				var n = half ? 6 : 4;
				for (var i = 0; i < n; i++)
					Lob(b.MidX, b.Y, dx + (i - (n - 1) / 2.0) * 48);
				BossTo(BossState.Rest, half ? 1.0 : 1.3);
				break;
		}
	}
}
