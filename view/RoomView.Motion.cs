using System;
using System.Collections.Generic;
using Godot;
using static Sprites;

// 動作的重量。規則只管位置和速度，這裡看速度怎麼變，算出身體慢了多少、鏡頭被拖了多遠。
// 都是同一套：速度一變，掛在彈簧上的東西先留在原地，再追上來、過頭、彈回去。
public partial class RoomView
{
	// 一個有重量的身體：上半身往旁邊歪幾像素、拉高或壓扁幾像素
	class Sway(double hz, double gain)
	{
		Spring _lean = new(hz, 0.42), _tall = new(hz * 0.95, 0.5);
		double _vx;

		public double Lean => _lean.At;
		public int Tall => Math.Clamp((int)Px(_tall.At), -2, 2);
		public int Bend(int most) => Math.Clamp((int)Px(_lean.At), -most, most);

		public void Step(double vx, double lean, double tall, double dt)
		{
			_lean.Speed -= (vx - _vx) * gain;
			_vx = vx;
			_lean.Step(lean, dt);
			_tall.Step(tall, dt);
		}

		// 直接拉到這裡再放手，當下那一格就看得到
		public void Pull(double lean, double speed = 0) => (_lean.At, _lean.Speed) = (lean, speed);

		public void Squash(double tall) => (_tall.At, _tall.Speed) = (tall, 0);

		public void Rest(double vx)
		{
			_vx = vx;
			Pull(0);
			Squash(0);
		}
	}

	record struct Puff(double X, double Y, int Half, double T); // Half：-1 只畫左半，1 只畫右半，0 全部
	record struct Ghost(Vector2 Foot, int Face, int Frame, double T);

	const double HeavyFall = 330; // 落地時比這個快才算重，大約掉四格高。平地跳一下是 316
	const double GhostSecs = 0.15, PuffFrame = 0.045;

	readonly Sway _body = new(5, 1.7), _big = new(2.6, 0.9); // 主角；同一間裡的大機器（老柵或大刷）
	Spring _packX = new(3.4, 0.32), _packY = new(3.4, 0.32); // 背囊和頭燈的光，比身體再慢一點
	Spring _camX = new(1.7, 0.85), _camY = new(4.5, 0.6), _kick = new(12, 0.22);
	Spring _hang = new(1.1, 0.1); // 掛在井口鉤子上的燈，會晃
	Vector2 _kickWay, _shift;
	readonly List<Puff> _puffs = [];
	readonly List<Ghost> _ghosts = [];
	Vector2 _was; // 上一格的速度
	bool _wasGround, _wasDash, _wasHung, _rang; // _rang：這一揮敲在鐵上了
	int _wasFace = 1, _wasStruck;
	double _wasShake, _wasMid, _wasSwing, _wasStun, _air, _fall, _beam = 1, _open = 1, _strain, _pull;
	int _click;

	// 換了地方，從頭開始，不要把上一間的力氣帶過來
	void Settle()
	{
		var h = Game.Hero;
		_body.Rest(h.Vx);
		_big.Rest(0);
		_packX.At = _packX.Speed = _packY.At = _packY.Speed = _kick.At = _kick.Speed = _camY.At = _camY.Speed = _aside = _air = _fall = 0;
		_reel = Settled;
		_puffs.Clear();
		_ghosts.Clear();
		(_was, _wasGround, _wasDash, _wasFace, _wasShake, _wasMid) = (new Vector2((float)h.Vx, (float)h.Vy), h.Ground, h.DashT > 0, h.Face, Game.Shake, h.MidX);
		_open = h.Covered ? 0 : 1;
	}

	void Sense(double dt)
	{
		var h = Game.Hero;
		var play = Game.Mode == Mode.Play;
		var v = play ? new Vector2((float)h.Vx, (float)h.Vy) : Vector2.Zero; // 講話時規則的速度還留著，畫面上人是站住的
		var dash = play && h.DashT > 0;
		_open = Mathf.MoveToward(_open, h.Covered ? 0 : 1, dt * 4); // 遮燈馬上有效，光慢慢收，連按才不會閃
		_glow = Mathf.MoveToward(_glow, LampSize(), dt * 200);
		_beam = Mathf.MoveToward(_beam, 1, dt * 7);
		_air = h.Ground || h.DashT > 0 || !play ? 0 : _air + dt; // 衝刺完會有一格沒踩到地，不能算跳
		_kick.Step(0, dt);
		if (Game.StopT > 0 && play && Hits(h) == _wasStruck && Game.Shake <= _wasShake) // 打中的那一下，身體也停住
			return;

		var hung = Game.Day?.State == DayState.Hang;
		if (hung && !_wasHung)
			_hang.At = 5;
		_wasHung = hung;
		_hang.Step(0, dt);
		if (Math.Abs(h.MidX - _wasMid) > 40 && play && !Straining) // 被放回安全的地方
			Settle();
		_wasMid = h.MidX;
		if (play)
			FeelHits(h);
		if (h.Face != _wasFace) // 轉身：光先收掉再從另一邊亮起來，背囊還留在原來那一邊
		{
			_beam = 0.25;
			_packX.At = _wasFace * 2;
			if (h.Ground && Math.Abs(v.X) > 60)
				_puffs.Add(new Puff(h.MidX, h.Y + h.H, _wasFace, 0));
		}
		else if (_wasGround && h.Ground && !dash && !_wasDash && Math.Abs(_was.X) >= Feel.Speed && Math.Abs(v.X) < Feel.Speed && play) // 急停
			_puffs.Add(new Puff(h.MidX, h.Y + h.H, h.Face, 0));

		if (dash && !_wasDash) // 起衝：先往後一縮，再彈出去
		{
			_body.Rest(h.Vx);
			_body.Pull(-6 * h.Face);
			_camX.Speed -= 170 * h.Face;
			_puffs.Add(new Puff(h.MidX, h.Y + h.H, -h.Face, 0));
		}
		if (_was.Y >= 0 && v.Y < -200) // 起跳、往上噴
			_body.Squash(2.6);
		if (h.Ground && !_wasGround && play)
			Land(h, _was.Y);
		if (!Straining && _strain > 0.3 && _act == 0) // 放開用力拉著的東西，人往後彈
			if (_held)
				LetFly();
			else
				_body.Pull(-5 * _face);
		_strain = Straining ? _strain + dt : 0;
		_pull = Straining ? _pull : 0;
		if (play && h.StunT > _wasStun) // 被打到：頭往後甩，整個人歪掉
		{
			_body.Rest(v.X);
			_body.Pull(6 * Math.Sign(v.X));
		}
		_wasStun = h.StunT;
		var lean = _pull * _face;
		if (_reel < ReelSecs)
			lean = Reel();
		else if (play && h.StunT > 0)
			lean = 4 * Math.Sign(v.X);
		else if (play && h.Swing > 0 && !_rang)
			lean = (h.Swing > Feel.AttackTime - WindSecs && _wasStruck == 0 ? -3 : h.Swing > 0.05 ? 4 : 0) * h.Face;
		_body.Step(v.X, lean, h.Ground || dash ? 0 : Math.Abs(v.Y) > 190 ? 1 : 0, dt);
		_packX.Speed -= (v.X - _was.X) * 0.55;
		_packY.Speed -= (v.Y - _was.Y) * 0.35;
		_packX.Step(0, dt);
		_packY.Step(0, dt);
		if (Game.Boss is { } boss)
			FeelBoss(boss, dt);
		else if (Game.Brush is { } brush)
			_big.Step(brush.Vx, brush.State == BrushState.Wind ? -4 * brush.Dir : 0, 0, dt);
		if (play) // 講話時鏡頭不動
		{
			_camX.Step(Math.Clamp(v.X / Feel.Speed, -1.2, 1.2) * 10, dt);
			_camY.Step(OnEdge ? Under : 0, dt);
		}
		FeelGhosts(h, dash, dt);
		(_was, _wasGround, _wasDash, _wasFace) = (v, h.Ground, dash, h.Face);
	}

	void Land(Hero h, double speed)
	{
		var heavy = speed > HeavyFall;
		_body.Squash(heavy ? -4.5 : speed > 200 ? -2.6 : -1.4);
		if (!heavy)
			return;
		_puffs.Add(new Puff(h.MidX, h.Y + h.H, 0, 0));
		_camY.At = 3;
	}

	// 深閥放手：拉了多久就彈多遠。先往後飛一步，踩住，再踉蹌一步，站穩
	const double ReelSecs = 0.55, Settled = 9, StepSecs = 0.16;
	double _reel = Settled, _reelFrom, _reelFar;
	int _reelStep;

	void LetFly()
	{
		var power = Math.Clamp(_strain / 2, 0.4, 1);
		(_reel, _reelFrom, _reelFar, _reelStep) = (0, _aside, 30 * power, 0);
		_body.Pull(-9 * power * _face);
		Kick(new Vector2(-_face, 0), Game.Valve == null ? 6 : 4);
		Spray(8, _foot.X + _face * 20, _foot.Y - 30, 130, 0.35, 2, RustLit, 300, 30);
		_puffs.Add(new Puff(_foot.X, _foot.Y, _face, 0));
	}

	// 身體要往哪邊歪。腳踩下去的時候沉一下、揚起灰
	double Reel()
	{
		var step = _reel < 0.12 ? 0 : _reel < 0.3 ? 1 : 2;
		if (step > _reelStep)
		{
			_reelStep = step;
			_body.Squash(-3);
			_puffs.Add(new Puff(_foot.X, _foot.Y, -_face, 0));
		}
		return (step == 0 ? -7 : step == 1 ? -4 : 3) * _face; // 往後倒，再往前撲才站得住
	}

	double ReelBack()
	{
		static double Out(double k) => 1 - Math.Pow(1 - Math.Clamp(k, 0, 1), 2);
		return _reelFar * (0.6 * Out(_reel / 0.12) + 0.4 * Out((_reel - StepSecs) / 0.14));
	}

	// 揮扳手：0.05 秒往後拉，甩出去，被扳手帶過頭，再收回來。打中了直接從甩出去開始
	const double WindSecs = 0.05;

	// 打中東西、整個房間在震：往打的方向推一下再彈回來，不是亂抖
	void FeelHits(Hero h)
	{
		var n = Hits(h);
		if (h.Swing > _wasSwing) // 揮之前先往後拉一下
		{
			_body.Pull(-3 * h.Face);
			_rang = false;
		}
		else if (!_rang && _wasSwing > Feel.AttackTime - WindSecs && h.Swing <= Feel.AttackTime - WindSecs && h.Swing > 0)
			_body.Pull(h.Face, 90 * h.Face);
		if (n > _wasStruck)
		{
			var hard = h.Struck[^1] is string or Boss; // 敲在鐵上，手會被震回來
			_rang |= hard;
			Kick(new Vector2(h.Face, 0), hard ? 4 : 3);
			_body.Pull((hard ? -4 : 5) * h.Face);
		}
		else if (h.Swing > 0 && !_rang && h.Swing < Feel.AttackTime - 0.05 && HitsDoor(h))
		{
			_rang = true;
			Kick(new Vector2(h.Face, 0), 3);
			_body.Pull(-4 * h.Face);
			Spray(7, h.MidX + h.Face * 20, h.MidY - 4, 150, 0.25, 2, Glow);
			_sound.Play("clank");
		}
		(_wasStruck, _wasSwing) = (n, h.Swing);
		if (Game.Shake > _wasShake)
			Kick(ShakeWay(h), Game.Shake * Game.Shake * 5 + 0.6);
		_wasShake = Game.Shake;
	}

	// 這一揮打中幾個東西了
	static int Hits(Hero h) => h.Swing > 0 ? h.Struck.Count : 0;

	// 扳手前面是關著的門。規則裡敲門沒有事，可是手要被震回來
	bool HitsDoor(Hero h)
	{
		var (tx, ty) = (World.Cell(h.MidX + h.Face * 22), World.Cell(h.MidY));
		return Game.World.Shut.Contains(Game.World.At(tx, ty)) && Game.World.At(tx, ty) != 'U';
	}

	Vector2 ShakeWay(Hero h)
	{
		if (h.StunT > 0 || _wasDash) // 被打飛、撞開鏽牆
			return new Vector2(Math.Sign(h.StunT > 0 ? h.Vx : h.Face), 0);
		if (Game.Brush != null)
			return new Vector2(Game.Brush.Dir, 0);
		if (Game.Boss is { State: BossState.Rest, Last: BossMove.Charge } b)
			return new Vector2(b.Face, 0);
		return Vector2.Down;
	}

	void Kick(Vector2 way, double px)
	{
		if (Math.Abs(_kick.At) > px)
			return;
		_kickWay = way;
		(_kick.At, _kick.Speed) = (px, 0);
	}

	const double Breaths = 2.2; // 老柵停下來喘，一秒幾口

	// 老柵：蓄力往後仰、衝的時候往前壓、跳起來拉長、砸下來壓扁，停下來的時候一起一伏地喘、煙囪冒氣
	void FeelBoss(Boss b, double dt)
	{
		if (b.State == BossState.Rest && _fall > 100)
			_big.Squash(-3.4);
		_fall = b.State == BossState.Slam ? b.Vy : 0;
		var wind = b.State == BossState.Wind;
		var pant = b.State == BossState.Rest;
		if (pant && Math.Floor(_t * Breaths) != Math.Floor((_t - dt) * Breaths))
			Spray(6, b.MidX + b.Face * 21, b.Y - 4, 18, 0.6, 3, SteamLit, -70, 25);
		_big.Step(b.Vx, wind ? -5 * b.Face : b.State == BossState.Charge ? 3 * b.Face : 0, b.State == BossState.Slam && b.Vy < -100 ? 2 : wind && b.Last == BossMove.Slam ? -2 : pant ? Math.Sin(_t * Breaths * Math.Tau) * 3 : 0, dt);
	}

	void FeelGhosts(Hero h, bool dash, double dt)
	{
		for (var i = _ghosts.Count - 1; i >= 0; i--)
			if ((_ghosts[i] = _ghosts[i] with { T = _ghosts[i].T + dt }).T > GhostSecs)
				_ghosts.RemoveAt(i);
		for (var i = _puffs.Count - 1; i >= 0; i--)
			if ((_puffs[i] = _puffs[i] with { T = _puffs[i].T + dt }).T > PuffFrame * 8)
				_puffs.RemoveAt(i);
		if (dash && (_ghosts.Count == 0 || _ghosts[^1].T > 0.045))
			_ghosts.Add(new Ghost(new Vector2(Px(h.MidX) + Math.Clamp(Px(_body.Lean), -6, 6), Px(h.Y + h.H)), h.Face, Frame(24), 0));
	}

	// ---- 使力的事：總閥、拉桿、深閥 ----
	// 規則一按就算數。畫面補上使力的樣子，做完紙或對話框才出來，再按一下可以跳過。

	const double ValveStep = 0.27, ValveSecs = 1.15, LeverSnap = 0.2, LeverSecs = 0.4;
	char _act; // 'V' 正在轉開總閥，'T' 正在拉拉桿，沒有是 0
	double _actT;
	bool _wasDone, _wasLever, _closing; // _closing：流十天時按住要關總閥

	// 深閥最後一次放手，等人站穩了才開始講話
	public bool Acting => _act != 0 || _reel < ReelSecs && Game.Mode == Mode.Tell;

	// 正抓著總閥、拉桿或深閥
	bool Straining => _act != 0 || _closing || Game.Valve?.State == ValveState.Hold;

	void WatchActs(double dt)
	{
		var lever = Game.Taken.Contains("lever");
		if (Game == _game && Game.Done != _wasDone)
			(_act, _actT, _click) = ('V', 0, 0);
		if (Game == _game && lever != _wasLever)
			(_act, _actT, _click) = ('T', 0, 0);
		(_wasDone, _wasLever) = (Game.Done, lever);
		// 走開以後規則的 Hold 會停在原來的數字，所以還要看人是不是站在閥旁邊
		_closing = Game.Day is { State: DayState.None, Hold: > 0 } && Game.Hero.Vx == 0 && Game.World.Markers.Exists(m => m.Ch == 'V' && m.Room == Game.Room && Math.Abs(m.Tx * Tile + 8 - Game.Hero.MidX) <= 18);
		if (_act != 0)
		{
			_actT += dt;
			var skip = _actT > 0.15 && Hud.Pressed();
			if (skip || _actT > (_act == 'V' ? ValveSecs : LeverSecs) || Game.Page > 0)
				(_act, _strain) = ('\0', 0);
		}
		if (_reel is > 0.15 and < ReelSecs && Game.Mode == Mode.Tell && Hud.Pressed())
			_reel = ReelSecs;
		if (_act == 'V')
			Turn(_actT, ValveStep, 3);
		else if (_act == 'T')
			Turn(_actT, LeverSnap, 1);
		else if (_closing)
			Turn(Game.Day.Hold, 0.5, 3);
		else if (Game.Valve?.State == ValveState.Hold) // 越拉越往後仰，後來手會抖
			_pull = -Math.Min(3.4, 1 + _strain * 0.6) + (_strain > 3 ? Math.Sin(_t * 38) * 0.7 : 0);
		else
			_click = 0;
	}

	// 一段一段轉：每一段越拉越往後，「卡」一聲鬆一下。最後一段整個鬆開
	void Turn(double t, double step, int steps)
	{
		var n = Math.Min(steps, (int)(t / step));
		var k = t / step - n;
		_pull = n == steps ? 0 : -1 - 3 * k + (k > 0.5 ? Math.Sin(_t * 60) * 0.6 : 0);
		if (n <= _click)
			return;
		_click = n;
		var loose = n == steps;
		_body.Pull(!loose ? _face : _act == 'T' ? 5 * _face : -5 * _face); // 鬆開的那一下，往後跌；拉桿是往前撲
		Kick(loose ? Vector2.Down : new Vector2(_face, 0), loose ? 4 : 2);
		Spray(loose ? 10 : 4, _foot.X + _face * 16, _foot.Y - 26, 90, 0.4, 2, !loose ? Rust : _act == 'V' ? ClearLit : RustLit, 300, 30);
		_sound.Play(loose ? "gate" : "clank");
		if (loose && _act == 'V')
			_sound.Play("water");
	}
}
